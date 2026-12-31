using System.Text.Json;
using LaraSharp.Tools.Tests.TestSupport;
using Microsoft.AspNetCore.Http;
using Xunit;

namespace LaraSharp.Tools.Tests;

[Collection("GitHub tool")]
public sealed class GitHubPullRequestTests(GitHubToolFixture tool)
{
    private const string Event = """{"action":"synchronize","pull_request":{"number":42}}""";
    private const string Pull = """{"number":42,"state":"open","merged":false,"changed_files":1,"user":{"login":"alice","type":"User"},"author_association":"NONE","base":{"ref":"main"}}""";
    private const string Graph =
        """{"data":{"repository":{"pullRequest":{"id":"PR_42","closingIssuesReferences":{"nodes":[],"pageInfo":{"hasNextPage":false,"endCursor":null}}}},"node":{"__typename":"PullRequest","closingIssuesReferences":{"nodes":[],"pageInfo":{"hasNextPage":false,"endCursor":null}}}}}""";

    [Fact]
    public async Task MergedPull_ReleasesClaimWithoutRunningGate()
    {
        await using var server = await GitHubLoopbackServer.StartAsync(async (context, request) =>
        {
            var body = request.Method != "GET" && !request.Path.EndsWith("/graphql", StringComparison.Ordinal)
                ? "{}"
                : request.Path.EndsWith("/pulls/42", StringComparison.Ordinal)
                    ? Pull.Replace("\"merged\":false", "\"merged\":true,\"merged_at\":\"2026-01-01T00:00:00Z\"", StringComparison.Ordinal)
                    : request.Path.EndsWith("/issues/42/comments", StringComparison.Ordinal)
                        ? """[{"id":10,"user":{"login":"github-actions[bot]"},"body":"<!-- pr-gate:claim issue=repo#7 author=alice -->"}]"""
                        : request.Path.EndsWith("/graphql", StringComparison.Ordinal)
                            ? Graph
                            : request.Path.EndsWith("/issues/7", StringComparison.Ordinal)
                                ? """{"state":"open","assignees":[{"login":"alice"}],"labels":[{"name":"claimed"}]}"""
                                : request.Path.EndsWith("/issues/7/comments", StringComparison.Ordinal)
                                    ? """[{"id":20,"user":{"login":"github-actions[bot]"},"body":"<!-- pr-gate:claim pr=42 author=alice -->"}]"""
                                    : request.Path.EndsWith("/issues/7/events", StringComparison.Ordinal)
                                        ? """[{"event":"assigned","assignee":{"login":"alice"},"assigner":{"login":"github-actions[bot]"},"created_at":"2026-01-01T00:00:00Z"}]"""
                                        : "[]";
            await JsonAsync(context, body);
        });
        var result = await RunAsync(server.Address);
        Assert.True(result.ExitCode == 0, result.Output);
        Assert.Contains(server.Requests, request => request.Method == "DELETE" && request.Path.EndsWith("/issues/7/assignees", StringComparison.Ordinal));
        Assert.Contains(server.Requests, request => request.Method == "DELETE" && request.Path.EndsWith("/issues/42/labels/claimed", StringComparison.Ordinal));
        Assert.Contains(server.Requests, request => request.Method == "DELETE" && request.Path.EndsWith("/issues/comments/10", StringComparison.Ordinal));
        Assert.DoesNotContain(server.Requests, request => request.Method == "PATCH" || request.Path.EndsWith("/files", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(1, false)]
    [InlineData(2, true)]
    [InlineData(0, true)]
    public async Task Gate_ExemptionRequiresCompleteFileList(int changedFiles, bool closes)
    {
        await using var server = await GitHubLoopbackServer.StartAsync(async (context, request) =>
        {
            var body = request.Path.EndsWith("/pulls/42", StringComparison.Ordinal)
                ? Pull.Replace("\"changed_files\":1", $"\"changed_files\":{changedFiles}", StringComparison.Ordinal)
                : request.Path.EndsWith("/files", StringComparison.Ordinal)
                    ? """[{"filename":"docs/a.md"}]"""
                    : request.Path.EndsWith("/graphql", StringComparison.Ordinal)
                        ? Graph
                        : request.Method == "GET"
                            ? "[]"
                            : "{}";
            await JsonAsync(context, body);
        });
        var result = await RunAsync(server.Address);
        Assert.True(result.ExitCode == 0, result.Output);
        Assert.Equal(closes, server.Requests.Any(request => request.Method == "PATCH" && request.Path.EndsWith("/pulls/42", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task Rest_SecondFilePageChangesGateDecision()
    {
        await using var server = await GitHubLoopbackServer.StartAsync(async (context, request) =>
        {
            if (request.Path.EndsWith("/pulls/42", StringComparison.Ordinal))
            {
                await JsonAsync(context, Pull);

                return;
            }

            if (request.Path.EndsWith("/files", StringComparison.Ordinal))
            {
                if (context.Request.Query["page"] == "2")
                {
                    await JsonAsync(context, """[{"filename":"src/a.cs"}]""");

                    return;
                }

                context.Response.Headers.Link = $"<{context.Request.Scheme}://{context.Request.Host}/repos/owner/repo/pulls/42/files?per_page=100&page=2>; rel=\"next\"";
                await JsonAsync(context, """[{"filename":"docs/a.md"}]""");

                return;
            }

            if (request.Path.EndsWith("/graphql", StringComparison.Ordinal))
            {
                await JsonAsync(context, Graph);

                return;
            }

            if (request.Method == "GET")
            {
                await JsonAsync(context, "[]");

                return;
            }

            await JsonAsync(context, "{}");
        });
        var result = await RunAsync(server.Address);
        Assert.True(result.ExitCode == 0, result.Output);
        Assert.Equal(2, server.Requests.Count(request => request.Path.EndsWith("/files", StringComparison.Ordinal)));
        var writes = server.Requests.Where(request => request.Method != "GET" && !request.Path.EndsWith("/graphql", StringComparison.Ordinal)).ToArray();
        Assert.Equal(new[] { "POST", "PATCH" }, writes.Select(request => request.Method));
        Assert.EndsWith("/issues/42/comments", writes[0].Path);
        Assert.EndsWith("/pulls/42", writes[1].Path);
    }

    [Fact]
    public async Task Gate_CloseFailsAfterReopen_RerunReusesPostTransitionComment()
    {
        string? posted = null;
        var closes = 0;
        await using var server = await GitHubLoopbackServer.StartAsync(async (context, request) =>
        {
            if (request.Method == "POST" && request.Path.EndsWith("/comments", StringComparison.Ordinal))
            {
                using var document = JsonDocument.Parse(request.Body);
                posted = document.RootElement.GetProperty("body").GetString();
                await JsonAsync(context, "{}");

                return;
            }

            if (request.Method == "PATCH")
            {
                closes++;
                if (closes == 1) context.Response.StatusCode = 500;
                await JsonAsync(context, "{}");

                return;
            }

            if (request.Path.EndsWith("/pulls/42", StringComparison.Ordinal))
            {
                await JsonAsync(context, Pull);

                return;
            }

            if (request.Path.EndsWith("/files", StringComparison.Ordinal))
            {
                await JsonAsync(context, """[{"filename":"src/a.cs"}]""");

                return;
            }

            if (request.Path.EndsWith("/graphql", StringComparison.Ordinal))
            {
                await JsonAsync(context, Graph);

                return;
            }

            if (request.Path.EndsWith("/events", StringComparison.Ordinal))
            {
                await JsonAsync(context, """[{"event":"closed","created_at":"2026-01-01T00:00:00Z"},{"event":"reopened","created_at":"2026-01-02T00:00:00Z"}]""");

                return;
            }

            if (request.Path.EndsWith("/comments", StringComparison.Ordinal) && posted is not null)
            {
                await JsonAsync(context, JsonSerializer.Serialize(new[] { new { user = new { login = "github-actions[bot]" }, body = posted, created_at = "2026-01-03T00:00:00Z" } }));

                return;
            }

            await JsonAsync(context, "[]");
        });
        var first = await RunAsync(server.Address);
        Assert.NotEqual(0, first.ExitCode);
        Assert.Contains("Failed to close pull request for pull request 42.", first.Output);
        Assert.Equal(1, first.Output.Split("[LaraSharp.Tools] Failed", StringSplitOptions.None).Length - 1);
        Assert.DoesNotContain("test-secret", first.Output);
        Assert.DoesNotContain(server.Address.ToString(), first.Output);
        Assert.Equal("PATCH", server.Requests.Last().Method);
        var second = await RunAsync(server.Address);
        Assert.True(second.ExitCode == 0, second.Output);
        var writes = server.Requests.Where(request => request.Method == "PATCH" ||
                                                      request.Method == "POST" && request.Path.EndsWith("/comments", StringComparison.Ordinal)).ToArray();
        Assert.Equal(new[] { "POST", "PATCH", "PATCH" }, writes.Select(request => request.Method));
        Assert.Equal(2, closes);
    }

    [Theory]
    [InlineData("read")]
    [InlineData("write")]
    [InlineData("graphql")]
    public async Task Failure_ReportsOperationOnceWithoutCredentials(string scenario)
    {
        const string sensitive = "private-response-and-test-secret";
        await using var server = await GitHubLoopbackServer.StartAsync(async (context, request) =>
        {
            var failRead = scenario == "read" && request.Path.EndsWith("/issues/42/events", StringComparison.Ordinal);
            var failWrite = scenario == "write" && request.Method == "POST" && request.Path.EndsWith("/comments", StringComparison.Ordinal);
            var failGraph = scenario == "graphql" && request.Path.EndsWith("/graphql", StringComparison.Ordinal);

            if (failRead || failWrite || failGraph)
            {
                context.Response.StatusCode = 500;
                await JsonAsync(context, $$"""{"message":"{{sensitive}}"}""");

                return;
            }

            if (request.Path.EndsWith("/pulls/42", StringComparison.Ordinal))
            {
                await JsonAsync(context, Pull);

                return;
            }

            if (request.Path.EndsWith("/files", StringComparison.Ordinal))
            {
                await JsonAsync(context, """[{"filename":"src/a.cs"}]""");

                return;
            }

            if (request.Path.EndsWith("/graphql", StringComparison.Ordinal))
            {
                await JsonAsync(context, Graph);

                return;
            }

            await JsonAsync(context, "[]");
        });
        var result = await RunAsync(server.Address);
        Assert.NotEqual(0, result.ExitCode);
        var operation = "read gate history";
        if (scenario == "write") operation = "comment on pull request";
        if (scenario == "graphql") operation = "read linked issues";
        Assert.Contains($"Failed to {operation} for pull request 42.", result.Output);
        Assert.Contains("Failure type:", result.Output);
        if (scenario != "graphql") Assert.Contains("HTTP status: 500", result.Output);
        Assert.Equal(1, result.Output.Split("[LaraSharp.Tools] Failed", StringSplitOptions.None).Length - 1);
        Assert.DoesNotContain("test-secret", result.Output);
        Assert.DoesNotContain(sensitive, result.Output);
        Assert.DoesNotContain(server.Address.ToString(), result.Output);
        Assert.DoesNotContain(server.Requests, request => request.Method == "PATCH");
    }

    [Theory]
    [InlineData("pagination")]
    [InlineData("rest-redirect")]
    [InlineData("graphql-redirect")]
    public async Task Origin_CrossOriginTarget_StopsBeforeWrites(string scenario)
    {
        await using var destination = await GitHubLoopbackServer.StartAsync((context, _) => JsonAsync(context, "{}"));
        await using var server = await GitHubLoopbackServer.StartAsync(async (context, request) =>
        {
            if (scenario == "pagination" && request.Path.EndsWith("/issues/42/comments", StringComparison.Ordinal))
            {
                context.Response.Headers.Link = $"<{destination.Address}next>; rel=\"next\"";
                await JsonAsync(context, "[]");

                return;
            }

            if (scenario == "rest-redirect" && request.Path.EndsWith("/pulls/42", StringComparison.Ordinal) ||
                scenario == "graphql-redirect" && request.Path.EndsWith("/graphql", StringComparison.Ordinal))
            {
                context.Response.StatusCode = 307;
                context.Response.Headers.Location = destination.Address.ToString();

                return;
            }

            if (request.Path.EndsWith("/pulls/42", StringComparison.Ordinal))
            {
                await JsonAsync(context, Pull);

                return;
            }

            if (request.Path.EndsWith("/files", StringComparison.Ordinal))
            {
                await JsonAsync(context, """[{"filename":"src/a.cs"}]""");

                return;
            }

            await JsonAsync(context, "[]");
        });
        var result = await RunAsync(server.Address);
        Assert.NotEqual(0, result.ExitCode);
        Assert.Empty(destination.Requests);
        Assert.DoesNotContain(server.Requests, request => request.Method != "GET" && !request.Path.EndsWith("/graphql", StringComparison.Ordinal));
        Assert.Equal(1, result.Output.Split("[LaraSharp.Tools] Failed", StringSplitOptions.None).Length - 1);
        Assert.DoesNotContain("test-secret", result.Output);
        Assert.DoesNotContain(destination.Address.ToString(), result.Output);
    }

    [Theory]
    [InlineData("opened")]
    [InlineData("edited")]
    public async Task Graph_RetryTraversals_ReuseCursorAndWaitBetweenChecks(string action)
    {
        var checks = new List<DateTimeOffset>();
        var cursors = new List<string?>();
        await using var server = await GitHubLoopbackServer.StartAsync(async (context, request) =>
        {
            if (request.Path.EndsWith("/graphql", StringComparison.Ordinal))
            {
                using var document = JsonDocument.Parse(request.Body);
                var variables = document.RootElement.GetProperty("variables");
                var cursor = variables.TryGetProperty("__after", out var after) ? after.GetString() : null;
                cursors.Add(cursor);

                if (cursor is null)
                {
                    checks.Add(DateTimeOffset.UtcNow);
                    await JsonAsync(context, Graph.Replace("\"hasNextPage\":false,\"endCursor\":null",
                        "\"hasNextPage\":true,\"endCursor\":\"same\"", StringComparison.Ordinal));

                    return;
                }

                await JsonAsync(context, Graph);

                return;
            }

            if (request.Path.EndsWith("/pulls/42", StringComparison.Ordinal))
            {
                await JsonAsync(context, Pull);

                return;
            }

            if (request.Path.EndsWith("/files", StringComparison.Ordinal))
            {
                await JsonAsync(context, """[{"filename":"src/a.cs"}]""");

                return;
            }

            await JsonAsync(context, "[]");
        });
        var eventJson = """{"action":"opened","pull_request":{"number":42}}""";
        if (action == "edited") eventJson = """{"action":"edited","pull_request":{"number":42},"changes":{"body":{"from":"old"}}}""";
        var result = await tool.ExecuteAsync(eventJson, server.Address, TestContext.Current.CancellationToken, command: "pr");
        Assert.True(result.ExitCode == 0, result.Output);
        Assert.Equal(new string?[] { null, "same", null, "same", null, "same" }, cursors);
        Assert.Equal(3, checks.Count);
        Assert.True(checks[1] - checks[0] >= TimeSpan.FromSeconds(2.9));
        Assert.True(checks[2] - checks[1] >= TimeSpan.FromSeconds(2.9));
        Assert.Equal(1, server.Requests.Count(request => request.Method == "PATCH"));
    }

    [Theory]
    [InlineData(301)]
    [InlineData(302)]
    [InlineData(307)]
    [InlineData(308)]
    public async Task Graph_SameOriginRedirect_PreservesPostAndContinuesPolicy(int status)
    {
        await using var server = await GitHubLoopbackServer.StartAsync(async (context, request) =>
        {
            if (request.Path == "/graphql")
            {
                context.Response.StatusCode = status;
                context.Response.Headers.Location = "/redirected/graphql";

                return;
            }

            var body = request.Path == "/redirected/graphql" ? Graph :
                request.Path.EndsWith("/pulls/42", StringComparison.Ordinal) ? Pull :
                request.Path.EndsWith("/files", StringComparison.Ordinal) ? """[{"filename":"src/a.cs"}]""" :
                request.Method == "GET" ? "[]" : "{}";
            await JsonAsync(context, body);
        });
        var result = await RunAsync(server.Address);
        Assert.True(result.ExitCode == 0, result.Output);
        var original = Assert.Single(server.Requests, request => request.Path == "/graphql" && request.Body.Contains("closingIssuesReferences", StringComparison.Ordinal));
        var redirected = Assert.Single(server.Requests, request => request.Path == "/redirected/graphql");
        Assert.Equal("POST", redirected.Method);
        Assert.Equal(original.Body, redirected.Body);
        Assert.Equal(original.Authorization, redirected.Authorization);
        Assert.Contains(server.Requests, request => request.Method == "PATCH" && request.Path.EndsWith("/pulls/42", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Graph_SecondPageRedirect_PreservesRequestAndContinuesPolicy()
    {
        await using var server = await GitHubLoopbackServer.StartAsync(async (context, request) =>
        {
            if (request.Path == "/graphql")
            {
                using var document = JsonDocument.Parse(request.Body);

                if (document.RootElement.GetProperty("variables").TryGetProperty("__after", out _))
                {
                    context.Response.StatusCode = 307;
                    context.Response.Headers.Location = "/redirected/graphql";

                    return;
                }

                await JsonAsync(context, Graph.Replace("\"hasNextPage\":false,\"endCursor\":null",
                    "\"hasNextPage\":true,\"endCursor\":\"next\"", StringComparison.Ordinal));

                return;
            }

            var body = request.Path == "/redirected/graphql" ? Graph :
                request.Path.EndsWith("/pulls/42", StringComparison.Ordinal) ? Pull :
                request.Path.EndsWith("/files", StringComparison.Ordinal) ? """[{"filename":"src/a.cs"}]""" :
                request.Method == "GET" ? "[]" : "{}";
            await JsonAsync(context, body);
        });
        var result = await RunAsync(server.Address);
        Assert.True(result.ExitCode == 0, result.Output);
        var redirected = Assert.Single(server.Requests, request => request.Path == "/redirected/graphql");
        var original = Assert.Single(server.Requests, request => request.Path == "/graphql" && request.Body == redirected.Body);
        Assert.Equal("POST", redirected.Method);
        Assert.Equal(original.Authorization, redirected.Authorization);
        Assert.Contains(server.Requests, request => request.Method == "PATCH" && request.Path.EndsWith("/pulls/42", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Graph_SecondPageContainsApprovedIssue_ClaimsIt()
    {
        var cursors = new List<string?>();
        await using var server = await GitHubLoopbackServer.StartAsync(async (context, request) =>
        {
            if (request.Path.EndsWith("/graphql", StringComparison.Ordinal))
            {
                using var document = JsonDocument.Parse(request.Body);
                var variables = document.RootElement.GetProperty("variables");
                var cursor = variables.TryGetProperty("__after", out var after) ? after.GetString() : null;
                cursors.Add(cursor);

                if (cursor is null)
                {
                    await JsonAsync(context, Graph.Replace("\"hasNextPage\":false,\"endCursor\":null",
                        "\"hasNextPage\":true,\"endCursor\":\"next\"", StringComparison.Ordinal));

                    return;
                }

                await JsonAsync(context, Graph.Replace("\"nodes\":[]",
                    "\"nodes\":[{\"number\":7,\"repository\":{\"name\":\"repo\",\"owner\":{\"login\":\"owner\"}}}]", StringComparison.Ordinal));

                return;
            }

            if (request.Path.EndsWith("/pulls/42", StringComparison.Ordinal))
            {
                await JsonAsync(context, Pull);

                return;
            }

            if (request.Path.EndsWith("/files", StringComparison.Ordinal))
            {
                await JsonAsync(context, """[{"filename":"src/a.cs"}]""");

                return;
            }

            if (request.Method == "GET" && request.Path.EndsWith("/issues/7", StringComparison.Ordinal))
            {
                await JsonAsync(context, """{"state":"open","assignees":[],"labels":[{"name":"help wanted"}]}""");

                return;
            }

            await JsonAsync(context, request.Method == "GET" ? "[]" : "{}");
        });
        var result = await RunAsync(server.Address);
        Assert.True(result.ExitCode == 0, result.Output);
        Assert.Equal(new string?[] { null, "next" }, cursors);
        Assert.Contains(server.Requests, request => request.Method == "POST" &&
                                                    request.Path.EndsWith("/issues/7/comments", StringComparison.Ordinal) &&
                                                    request.Body.Contains("pr-gate:claim pr=42", StringComparison.Ordinal));
        Assert.DoesNotContain(server.Requests, request => request.Method == "PATCH" && request.Path.EndsWith("/pulls/42", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("missing nodes", """{"data":{"repository":{"pullRequest":{"id":"PR_42","closingIssuesReferences":{"pageInfo":{"hasNextPage":false,"endCursor":null}}}}}}""")]
    [InlineData("missing page info", """{"data":{"repository":{"pullRequest":{"id":"PR_42","closingIssuesReferences":{"nodes":[]}}}}}""")]
    [InlineData("numeric page flag", """{"data":{"repository":{"pullRequest":{"id":"PR_42","closingIssuesReferences":{"nodes":[],"pageInfo":{"hasNextPage":0,"endCursor":null}}}}}}""")]
    [InlineData("null page flag", """{"data":{"repository":{"pullRequest":{"id":"PR_42","closingIssuesReferences":{"nodes":[],"pageInfo":{"hasNextPage":null,"endCursor":null}}}}}}""")]
    [InlineData("graphql errors", """{"errors":[{"message":"failure"}],"data":{"repository":null}}""")]
    public async Task Graph_InvalidPage_DoesNotWrite(string scenario, string graph)
    {
        await using var server = await GitHubLoopbackServer.StartAsync(async (context, request) =>
        {
            var body = request.Path.EndsWith("/pulls/42", StringComparison.Ordinal) ? Pull :
                request.Path.EndsWith("/files", StringComparison.Ordinal) ? """[{"filename":"src/a.cs"}]""" :
                request.Path.EndsWith("/graphql", StringComparison.Ordinal) ? graph : "[]";
            await JsonAsync(context, body);
        });
        var result = await RunAsync(server.Address);
        Assert.True(result.ExitCode != 0, scenario);
        Assert.DoesNotContain(server.Requests, request => request.Method == "PATCH" ||
                                                          request.Method == "POST" && request.Path.EndsWith("/comments", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("missing nodes")]
    [InlineData("missing page info")]
    [InlineData("numeric page flag")]
    public async Task Graph_InvalidSecondPage_DoesNotWrite(string scenario)
    {
        var graphRequests = 0;
        await using var server = await GitHubLoopbackServer.StartAsync(async (context, request) =>
        {
            if (request.Path.EndsWith("/graphql", StringComparison.Ordinal))
            {
                graphRequests++;
                var page = graphRequests == 1
                    ? Graph.Replace("\"hasNextPage\":false,\"endCursor\":null",
                        "\"hasNextPage\":true,\"endCursor\":\"next\"", StringComparison.Ordinal)
                    : scenario switch
                    {
                        "missing nodes" => Graph.Replace("\"nodes\":[],", "", StringComparison.Ordinal),
                        "missing page info" => Graph.Replace("\"pageInfo\":{\"hasNextPage\":false,\"endCursor\":null}", "\"pageInfo\":{}", StringComparison.Ordinal),
                        _ => Graph.Replace("\"hasNextPage\":false", "\"hasNextPage\":0", StringComparison.Ordinal)
                    };
                await JsonAsync(context, page);

                return;
            }

            var body = request.Path.EndsWith("/pulls/42", StringComparison.Ordinal) ? Pull :
                request.Path.EndsWith("/files", StringComparison.Ordinal) ? """[{"filename":"src/a.cs"}]""" : "[]";
            await JsonAsync(context, body);
        });
        var result = await RunAsync(server.Address);
        Assert.NotEqual(0, result.ExitCode);
        Assert.Equal(2, graphRequests);
        Assert.DoesNotContain(server.Requests, request => request.Method == "PATCH" ||
                                                          request.Method == "POST" && request.Path.EndsWith("/comments", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("""{"data":{"repository":{"pullRequest":{}}}}""")]
    [InlineData("""{"errors":[{"message":"failure"}],"data":null}""")]
    public async Task Gate_AuthorAssociationReadFails_DoesNotWrite(string graph)
    {
        await using var server = await GitHubLoopbackServer.StartAsync(async (context, request) =>
        {
            var body = request.Path.EndsWith("/pulls/42", StringComparison.Ordinal) ? Pull :
                request.Path.EndsWith("/graphql", StringComparison.Ordinal) ? graph : "[]";
            await JsonAsync(context, body);
        }, handleAuthorAssociation: false);
        var result = await RunAsync(server.Address);
        Assert.NotEqual(0, result.ExitCode);
        Assert.DoesNotContain(server.Requests, request => request.Method == "PATCH" ||
                                                          request.Method == "POST" && request.Path.EndsWith("/comments", StringComparison.Ordinal));
        Assert.DoesNotContain("test-secret", result.Output);
    }

    [Fact]
    public async Task Gate_StaleTrustedEvent_UsesLiveAssociation()
    {
        await using var server = await GitHubLoopbackServer.StartAsync(async (context, request) =>
        {
            var body = request.Path.EndsWith("/pulls/42", StringComparison.Ordinal) ? Pull :
                request.Path.EndsWith("/files", StringComparison.Ordinal) ? """[{"filename":"src/a.cs"}]""" :
                request.Path.EndsWith("/graphql", StringComparison.Ordinal) ? Graph :
                request.Method == "GET" ? "[]" : "{}";
            await JsonAsync(context, body);
        });
        var pullEvent = """{"action":"synchronize","pull_request":{"number":42,"author_association":"OWNER"}}""";
        var result = await tool.ExecuteAsync(pullEvent, server.Address, TestContext.Current.CancellationToken, command: "pr");
        Assert.True(result.ExitCode == 0, result.Output);
        Assert.Contains(server.Requests, request => request.Method == "PATCH" && request.Path.EndsWith("/pulls/42", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("merged")]
    [InlineData("closed")]
    [InlineData("missing-number")]
    public async Task Gate_IneligiblePullRequest_DoesNotWrite(string scenario)
    {
        await using var server = await GitHubLoopbackServer.StartAsync((context, request) =>
        {
            if (request.Path.EndsWith("/pulls/42", StringComparison.Ordinal))
            {
                var body = Pull;
                if (scenario == "merged") body = body.Replace("\"merged\":false", "\"merged\":true,\"merged_at\":\"2026-01-01T00:00:00Z\"", StringComparison.Ordinal);
                if (scenario == "closed") body = body.Replace("\"state\":\"open\"", "\"state\":\"closed\"", StringComparison.Ordinal);

                return JsonAsync(context, body);
            }

            return JsonAsync(context, "[]");
        });
        var eventJson = Event;
        if (scenario == "missing-number") eventJson = """{"action":"opened","pull_request":{}}""";
        var result = await tool.ExecuteAsync(eventJson, server.Address, TestContext.Current.CancellationToken, command: "pr");
        Assert.True(result.ExitCode == 0, result.Output);
        Assert.All(server.Requests, request =>
            Assert.True(request.Method == "GET" || request.Method == "POST" && request.Path.EndsWith("/graphql", StringComparison.Ordinal)));
        if (scenario == "missing-number") Assert.Empty(server.Requests);
    }

    [Fact]
    public async Task Claim_AssignmentFails_RerunReusesBothMarkers()
    {
        var graph = Graph.Replace("\"nodes\":[]",
            "\"nodes\":[{\"number\":7,\"repository\":{\"name\":\"repo\",\"owner\":{\"login\":\"owner\"}}}]", StringComparison.Ordinal);
        var attempt = 0;
        await using var server = await GitHubLoopbackServer.StartAsync(async (context, request) =>
        {
            if (request.Method == "POST" && request.Path.EndsWith("/assignees", StringComparison.Ordinal) && attempt == 0)
            {
                context.Response.StatusCode = 500;
                await JsonAsync(context, "{}");

                return;
            }

            if (request.Method != "GET" && !request.Path.EndsWith("/graphql", StringComparison.Ordinal))
            {
                await JsonAsync(context, "{}");

                return;
            }

            if (request.Path.EndsWith("/pulls/42", StringComparison.Ordinal))
            {
                await JsonAsync(context, Pull);

                return;
            }

            if (request.Path.EndsWith("/graphql", StringComparison.Ordinal))
            {
                await JsonAsync(context, graph);

                return;
            }

            if (request.Path.EndsWith("/files", StringComparison.Ordinal))
            {
                await JsonAsync(context, """[{"filename":"src/a.cs"}]""");

                return;
            }

            if (request.Path.EndsWith("/issues/7", StringComparison.Ordinal))
            {
                await JsonAsync(context, """{"state":"open","assignees":[],"labels":[{"name":"help wanted"}]}""");

                return;
            }

            if (attempt == 1 && request.Path.EndsWith("/issues/42/comments", StringComparison.Ordinal))
            {
                await JsonAsync(context, """[{"id":10,"user":{"login":"github-actions[bot]"},"body":"<!-- pr-gate:claim issue=repo#7 author=alice -->"}]""");

                return;
            }

            if (attempt == 1 && request.Path.EndsWith("/issues/7/comments", StringComparison.Ordinal))
            {
                await JsonAsync(context, """[{"id":20,"user":{"login":"github-actions[bot]"},"body":"<!-- pr-gate:claim pr=42 author=alice -->"}]""");

                return;
            }

            await JsonAsync(context, "[]");
        });
        var first = await RunAsync(server.Address);
        Assert.NotEqual(0, first.ExitCode);
        attempt = 1;
        var second = await RunAsync(server.Address);
        Assert.True(second.ExitCode == 0, second.Output);
        Assert.Equal(1, server.Requests.Count(request => request.Method == "POST" && request.Path.EndsWith("/issues/42/comments", StringComparison.Ordinal)));
        Assert.Equal(1, server.Requests.Count(request => request.Method == "POST" && request.Path.EndsWith("/issues/7/comments", StringComparison.Ordinal)));
        Assert.Equal(2, server.Requests.Count(request => request.Method == "POST" && request.Path.EndsWith("/assignees", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task Rest_RepeatedPage_StopsBeforeWrites()
    {
        await using var server = await GitHubLoopbackServer.StartAsync(async (context, request) =>
        {
            if (request.Path.EndsWith("/pulls/42", StringComparison.Ordinal))
            {
                await JsonAsync(context, Pull);

                return;
            }

            if (request.Path.EndsWith("/issues/42/comments", StringComparison.Ordinal))
            {
                context.Response.Headers.Link = "</repos/owner/repo/issues/42/comments?per_page=100>; rel=\"next\"";
            }

            await JsonAsync(context, "[]");
        });
        var result = await RunAsync(server.Address);
        Assert.NotEqual(0, result.ExitCode);
        Assert.Single(server.Requests, request => request.Path.EndsWith("/issues/42/comments", StringComparison.Ordinal));
        Assert.All(server.Requests, request => Assert.Equal("GET", request.Method));
    }

    [Theory]
    [InlineData("success")]
    [InlineData("retry")]
    [InlineData("failure")]
    [InlineData("setfailure")]
    [InlineData("readfailure")]
    [InlineData("alreadyset")]
    public async Task Milestone_ClaimedIssue_TransfersSafely(string scenario)
    {
        var graph = Graph.Replace("\"nodes\":[]",
            "\"nodes\":[{\"number\":7,\"repository\":{\"name\":\"repo\",\"owner\":{\"login\":\"owner\"}}}]", StringComparison.Ordinal);
        var removals = 0;
        await using var server = await GitHubLoopbackServer.StartAsync(async (context, request) =>
        {
            if (request.Path.EndsWith("/issues/42", StringComparison.Ordinal) &&
                (scenario == "readfailure" && request.Method == "GET" || scenario == "setfailure" && request.Method == "PATCH"))
            {
                context.Response.StatusCode = 500;
                await JsonAsync(context, "{}");

                return;
            }

            if (request.Method == "PATCH" && request.Path.EndsWith("/issues/7", StringComparison.Ordinal))
            {
                removals++;
                if (scenario == "failure" || scenario == "retry" && removals == 1) context.Response.StatusCode = 500;
                await JsonAsync(context, "{}");

                return;
            }

            var body = request.Method != "GET" && !request.Path.EndsWith("/graphql", StringComparison.Ordinal)
                ? "{}"
                : request.Path.EndsWith("/pulls/42", StringComparison.Ordinal)
                    ? Pull.Replace("\"base\":", "\"labels\":[{\"name\":\"claimed\"}],\"base\":", StringComparison.Ordinal)
                    : request.Path.EndsWith("/graphql", StringComparison.Ordinal)
                        ? graph
                        : request.Path.EndsWith("/files", StringComparison.Ordinal)
                            ? """[{"filename":"src/a.cs"}]"""
                            : request.Path.EndsWith("/issues/42", StringComparison.Ordinal)
                                ? scenario == "alreadyset" ? """{"milestone":{"number":5}}""" : "{}"
                                : request.Path.EndsWith("/issues/42/comments", StringComparison.Ordinal)
                                    ? """[{"id":10,"user":{"login":"github-actions[bot]"},"body":"<!-- pr-gate:claim issue=repo#7 author=alice -->"}]"""
                                    : request.Path.EndsWith("/issues/7", StringComparison.Ordinal)
                                        ? """{"state":"open","assignees":[{"login":"alice"}],"labels":[{"name":"claimed"}],"milestone":{"number":5}}"""
                                        : request.Path.EndsWith("/issues/7/comments", StringComparison.Ordinal)
                                            ? """[{"id":20,"user":{"login":"github-actions[bot]"},"body":"<!-- pr-gate:claim pr=42 author=alice -->"}]"""
                                            : "[]";
            await JsonAsync(context, body);
        });
        var result = await RunAsync(server.Address);
        var writes = server.Requests.Where(request => request.Method == "PATCH").ToArray();

        if (scenario == "readfailure")
        {
            Assert.NotEqual(0, result.ExitCode);
            Assert.DoesNotContain(server.Requests, request => request.Method != "GET" && !request.Path.EndsWith("/graphql", StringComparison.Ordinal));

            return;
        }

        Assert.Equal(scenario is "success" or "retry" or "alreadyset", result.ExitCode == 0);

        if (scenario != "alreadyset")
        {
            Assert.EndsWith("/issues/42", writes[0].Path);
            Assert.Equal(5, JsonDocument.Parse(writes[0].Body).RootElement.GetProperty("milestone").GetInt32());
        }

        Assert.Equal(scenario == "failure" ? 3 : scenario == "retry" ? 2 : scenario == "setfailure" ? 0 : 1, removals);
        Assert.All(writes.Where(request => request.Path.EndsWith("/issues/7", StringComparison.Ordinal)),
            request => Assert.Equal(JsonValueKind.Null, JsonDocument.Parse(request.Body).RootElement.GetProperty("milestone").ValueKind));
        Assert.Equal(writes.Length, server.Requests.Count(request => request.Method == "PATCH"));
    }

    [Fact]
    public async Task Claim_SequentialPullRequests_OnlyFirstClaimsIssue()
    {
        var issueClaim = "";
        var assigned = false;
        var graph = Graph.Replace("\"nodes\":[]",
            "\"nodes\":[{\"number\":7,\"repository\":{\"name\":\"repo\",\"owner\":{\"login\":\"owner\"}}}]", StringComparison.Ordinal);
        await using var server = await GitHubLoopbackServer.StartAsync(async (context, request) =>
        {
            if (request.Method == "POST" && request.Path.EndsWith("/issues/7/comments", StringComparison.Ordinal))
            {
                using var document = JsonDocument.Parse(request.Body);
                issueClaim = document.RootElement.GetProperty("body").GetString() ?? "";
            }

            if (request.Method == "POST" && request.Path.EndsWith("/issues/7/assignees", StringComparison.Ordinal))
            {
                assigned = true;
            }

            var response = request.Method != "GET" && !request.Path.EndsWith("/graphql", StringComparison.Ordinal)
                ? "{}"
                : request.Path.EndsWith("/pulls/42", StringComparison.Ordinal)
                    ? Pull
                    : request.Path.EndsWith("/pulls/43", StringComparison.Ordinal)
                        ? Pull.Replace("\"number\":42", "\"number\":43", StringComparison.Ordinal)
                            .Replace("\"alice\"", "\"bob\"", StringComparison.Ordinal)
                        : request.Path.EndsWith("/graphql", StringComparison.Ordinal)
                            ? graph
                            : request.Path.EndsWith("/files", StringComparison.Ordinal)
                                ? """[{"filename":"src/a.cs"}]"""
                                : request.Path.EndsWith("/issues/7", StringComparison.Ordinal)
                                    ? assigned ? """{"state":"open","assignees":[{"login":"alice"}],"labels":[{"name":"claimed"}]}"""
                                        : """{"state":"open","assignees":[],"labels":[{"name":"help wanted"}]}"""
                                    : request.Path.EndsWith("/issues/7/comments", StringComparison.Ordinal) && issueClaim != ""
                                        ? JsonSerializer.Serialize(new[] { new { id = 20, user = new { login = "github-actions[bot]" }, body = issueClaim } })
                                        : request.Path.EndsWith("/labels/claimed", StringComparison.Ordinal)
                                            ? """{"name":"claimed","color":"0e8a16"}"""
                                            : "[]";
            await JsonAsync(context, response);
        });

        var first = await RunAsync(server.Address);
        var second = await tool.ExecuteAsync("""{"action":"synchronize","pull_request":{"number":43}}""",
            server.Address, TestContext.Current.CancellationToken, command: "pr");

        Assert.True(first.ExitCode == 0, first.Output);
        Assert.True(second.ExitCode == 0, second.Output);
        var claim = Assert.Single(server.Requests, request =>
            request.Method == "POST" && request.Path.EndsWith("/issues/7/comments", StringComparison.Ordinal));
        Assert.Contains("pr-gate:claim pr=42 author=alice", claim.Body);
        Assert.Contains(server.Requests, request => request.Method == "PATCH" && request.Path.EndsWith("/pulls/43", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("new")]
    [InlineData("human")]
    [InlineData("competing")]
    [InlineData("failure")]
    [InlineData("readfailure")]
    [InlineData("missinglabel")]
    public async Task Claim_EligibleIssue_UsesOrderedEffects(string scenario)
    {
        var graph = Graph.Replace("\"nodes\":[]",
            "\"nodes\":[{\"number\":7,\"repository\":{\"name\":\"repo\",\"owner\":{\"login\":\"owner\"}}}]", StringComparison.Ordinal);
        await using var server = await GitHubLoopbackServer.StartAsync(async (context, request) =>
        {
            if (scenario == "missinglabel" && request.Method == "GET" && request.Path.EndsWith("/labels/claimed", StringComparison.Ordinal))
            {
                context.Response.StatusCode = 404;
                await JsonAsync(context, "{}");

                return;
            }

            if (scenario == "readfailure" && request.Method == "GET" && request.Path.EndsWith("/labels/claimed", StringComparison.Ordinal) ||
                scenario == "failure" && request.Method == "POST" && request.Path.EndsWith("/issues/7/assignees", StringComparison.Ordinal))
            {
                context.Response.StatusCode = 500;
                await JsonAsync(context, "{}");

                return;
            }

            var body = request.Method != "GET" && !request.Path.EndsWith("/graphql", StringComparison.Ordinal)
                ? "{}"
                : request.Path.EndsWith("/pulls/42", StringComparison.Ordinal)
                    ? Pull
                    : request.Path.EndsWith("/graphql", StringComparison.Ordinal)
                        ? graph
                        : request.Path.EndsWith("/files", StringComparison.Ordinal)
                            ? """[{"filename":"src/a.cs"}]"""
                            : request.Path.EndsWith("/issues/7", StringComparison.Ordinal)
                                ? scenario == "human" ? """{"state":"open","assignees":[{"login":"alice"}],"labels":[{"name":"help wanted"}]}"""
                                    : """{"state":"open","assignees":[],"labels":[{"name":"help wanted"}]}"""
                                : request.Path.EndsWith("/issues/7/comments", StringComparison.Ordinal) && scenario == "competing"
                                    ? """[{"id":21,"user":{"login":"github-actions[bot]"},"body":"<!-- pr-gate:claim pr=43 author=bob -->"}]"""
                                    : request.Path.EndsWith("/labels/claimed", StringComparison.Ordinal)
                                        ? """{"name":"claimed","color":"0e8a16"}"""
                                        : "[]";
            await JsonAsync(context, body);
        });
        var result = await RunAsync(server.Address);
        var writes = server.Requests.Where(request => request.Method != "GET" && !request.Path.EndsWith("/graphql", StringComparison.Ordinal)).ToArray();
        var prefix = "/repos/owner/repo";

        if (scenario == "readfailure")
        {
            Assert.NotEqual(0, result.ExitCode);
            Assert.Empty(writes);

            return;
        }

        if (scenario == "competing")
        {
            Assert.True(result.ExitCode == 0, result.Output);
            Assert.Equal(new[] { $"POST {prefix}/issues/42/comments", $"PATCH {prefix}/pulls/42" },
                writes.Select(request => $"{request.Method} {request.Path}"));

            return;
        }

        Assert.Equal(scenario != "failure", result.ExitCode == 0);
        var expected = new List<string> { $"POST {prefix}/issues/42/comments", $"POST {prefix}/issues/7/comments" };
        if (scenario == "missinglabel") expected.Add($"POST {prefix}/labels");
        if (scenario != "human") expected.Add($"POST {prefix}/issues/7/assignees");

        if (scenario != "failure")
        {
            expected.AddRange([$"POST {prefix}/issues/7/labels", $"DELETE {prefix}/issues/7/labels/help%20wanted", $"POST {prefix}/issues/42/labels"]);
        }

        Assert.Equal(expected, writes.Select(request => $"{request.Method} {request.Path}"));
        Assert.Contains("<!-- pr-gate:claim issue=repo#7 author=alice -->", writes[0].Body);
        Assert.Contains("<!-- pr-gate:claim pr=42 author=alice -->", writes[1].Body);
    }

    [Theory]
    [InlineData("stale", "github-actions[bot]")]
    [InlineData("human", "maintainer")]
    [InlineData("retained", "github-actions[bot]")]
    [InlineData("denied", "github-actions[bot]")]
    [InlineData("failure", "github-actions[bot]")]
    [InlineData("remaining", "github-actions[bot]")]
    [InlineData("unassigned", "github-actions[bot]")]
    public async Task Release_ClaimState_AppliesOrderedChanges(string scenario, string assigner)
    {
        var linked = scenario is "retained" or "denied";
        var graph = linked ? Graph.Replace("\"nodes\":[]",
            "\"nodes\":[{\"number\":7,\"repository\":{\"name\":\"repo\",\"owner\":{\"login\":\"owner\"}}}]", StringComparison.Ordinal) : Graph;
        await using var server = await GitHubLoopbackServer.StartAsync(async (context, request) =>
        {
            if (scenario == "failure" && request.Method == "DELETE" && request.Path.EndsWith("/labels/claimed", StringComparison.Ordinal))
            {
                context.Response.StatusCode = 500;
                await JsonAsync(context, "{}");

                return;
            }

            var body = request.Method != "GET" && !request.Path.EndsWith("/graphql", StringComparison.Ordinal)
                ? "{}"
                : request.Path.EndsWith("/pulls/42", StringComparison.Ordinal)
                    ? Pull
                    : request.Path.EndsWith("/issues/42/comments", StringComparison.Ordinal)
                        ? """[{"id":10,"user":{"login":"github-actions[bot]"},"body":"<!-- pr-gate:claim issue=repo#7 author=alice -->"}]"""
                        : request.Path.EndsWith("/graphql", StringComparison.Ordinal)
                            ? graph
                            : request.Path.EndsWith("/files", StringComparison.Ordinal)
                                ? """[{"filename":"src/a.cs"}]"""
                                : request.Path.EndsWith("/issues/7", StringComparison.Ordinal)
                                    ? scenario == "denied" ? """{"state":"closed","assignees":[{"login":"alice"}],"labels":[{"name":"claimed"}]}"""
                                    : scenario is "remaining" or "unassigned" ? """{"state":"open","assignees":[],"labels":[{"name":"claimed"}]}"""
                                    : """{"state":"open","assignees":[{"login":"alice"}],"labels":[{"name":"claimed"}]}"""
                                    : request.Path.EndsWith("/issues/7/comments", StringComparison.Ordinal)
                                        ? scenario == "remaining"
                                            ? """[{"id":20,"user":{"login":"github-actions[bot]"},"body":"<!-- pr-gate:claim pr=42 author=alice -->"},{"id":21,"user":{"login":"github-actions[bot]"},"body":"<!-- pr-gate:claim pr=43 author=bob -->"}]"""
                                            : """[{"id":20,"user":{"login":"github-actions[bot]"},"body":"<!-- pr-gate:claim pr=42 author=alice -->"}]"""
                                        : request.Path.EndsWith("/issues/7/events", StringComparison.Ordinal)
                                            ? scenario is "remaining" or "unassigned" ? "[]"
                                                : $$"""[{"event":"assigned","assignee":{"login":"alice"},"assigner":{"login":"{{assigner}}"},"created_at":"2026-01-01T00:00:00Z"}]"""
                                            : "[]";
            await JsonAsync(context, body);
        });

        var result = await RunAsync(server.Address);
        var writes = server.Requests.Where(request => request.Method != "GET" && !request.Path.EndsWith("/graphql", StringComparison.Ordinal))
            .Select(request => $"{request.Method} {request.Path}").ToArray();
        var prefix = "/repos/owner/repo";

        if (scenario == "retained")
        {
            Assert.True(result.ExitCode == 0, result.Output);
            Assert.Equal(new[] { $"POST {prefix}/issues/42/labels" }, writes);

            return;
        }

        if (scenario == "failure")
        {
            Assert.NotEqual(0, result.ExitCode);
            Assert.Equal(new[] { $"DELETE {prefix}/issues/comments/20", $"DELETE {prefix}/issues/7/labels/claimed" }, writes);

            return;
        }

        Assert.True(result.ExitCode == 0, result.Output);

        if (scenario is "remaining" or "unassigned")
        {
            var expected = scenario == "remaining"
                ? new[] { $"DELETE {prefix}/issues/comments/20", $"DELETE {prefix}/issues/42/labels/claimed", $"DELETE {prefix}/issues/comments/10" }
                : new[]
                {
                    $"DELETE {prefix}/issues/comments/20", $"POST {prefix}/issues/7/labels",
                    $"DELETE {prefix}/issues/7/labels/claimed", $"DELETE {prefix}/issues/42/labels/claimed", $"DELETE {prefix}/issues/comments/10"
                };
            Assert.Equal(expected.Concat(new[] { $"POST {prefix}/issues/42/comments", $"PATCH {prefix}/pulls/42" }), writes);

            return;
        }

        var release = scenario == "human"
            ? new[] { $"DELETE {prefix}/issues/comments/20", $"DELETE {prefix}/issues/7/labels/claimed", $"DELETE {prefix}/issues/42/labels/claimed", $"DELETE {prefix}/issues/comments/10" }
            : new[]
            {
                $"DELETE {prefix}/issues/comments/20", $"DELETE {prefix}/issues/7/labels/claimed", $"DELETE {prefix}/issues/7/assignees",
                $"POST {prefix}/issues/7/labels", $"DELETE {prefix}/issues/42/labels/claimed", $"DELETE {prefix}/issues/comments/10"
            };

        if (scenario == "denied")
        {
            release = [.. release.Take(3), .. release.Skip(4)];
            Assert.Equal(new[] { $"POST {prefix}/issues/42/comments", $"PATCH {prefix}/pulls/42" }.Concat(release), writes);
        }
        else
        {
            Assert.Equal(release.Concat(new[] { $"POST {prefix}/issues/42/comments", $"PATCH {prefix}/pulls/42" }), writes);
        }
    }

    [Fact]
    public async Task Gate_ReleaseAssignmentReadFails_DoesNotWrite()
    {
        await using var server = await GitHubLoopbackServer.StartAsync(async (context, request) =>
        {
            if (request.Path.EndsWith("/issues/7/events", StringComparison.Ordinal))
            {
                context.Response.StatusCode = 500;
                await JsonAsync(context, "{}");

                return;
            }

            var body = request.Path.EndsWith("/pulls/42", StringComparison.Ordinal)
                ? Pull
                : request.Path.EndsWith("/issues/42/comments", StringComparison.Ordinal)
                    ? """[{"id":10,"user":{"login":"github-actions[bot]"},"body":"<!-- pr-gate:claim issue=repo#7 author=alice -->"}]"""
                    : request.Path.EndsWith("/graphql", StringComparison.Ordinal)
                        ? Graph
                        : request.Path.EndsWith("/issues/7", StringComparison.Ordinal)
                            ? """{"state":"open","assignees":[],"labels":[]}"""
                            : "[]";
            await JsonAsync(context, body);
        });
        var result = await RunAsync(server.Address);
        Assert.NotEqual(0, result.ExitCode);
        Assert.Contains("read release assignment events", result.Output);
        Assert.Contains(server.Requests, request => request.Path.EndsWith("/issues/7/comments", StringComparison.Ordinal));
        Assert.DoesNotContain(server.Requests, request => request.Method != "GET" && !request.Path.EndsWith("/graphql", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Gate_ApprovedLinkedIssue_ReopensWithIssueReference()
    {
        var graph = Graph.Replace("\"nodes\":[]",
            "\"nodes\":[{\"number\":7,\"repository\":{\"name\":\"repo\",\"owner\":{\"login\":\"owner\"}}}]",
            StringComparison.Ordinal);
        await using var server = await GitHubLoopbackServer.StartAsync(async (context, request) =>
        {
            var body = request.Path.EndsWith("/pulls/42", StringComparison.Ordinal)
                ? Pull.Replace("\"state\":\"open\"", "\"state\":\"closed\"", StringComparison.Ordinal)
                : request.Path.EndsWith("/files", StringComparison.Ordinal)
                    ? """[{"filename":"src/a.cs"}]"""
                    : request.Path.EndsWith("/graphql", StringComparison.Ordinal)
                        ? graph
                        : request.Path.EndsWith("/issues/7", StringComparison.Ordinal)
                            ? """{"state":"open","assignees":[],"labels":[{"name":"help wanted"}]}"""
                            : request.Method == "GET" && request.Path.EndsWith("/issues/42/comments", StringComparison.Ordinal)
                                ? """[{"user":{"login":"github-actions[bot]"},"body":"<!-- pr-gate:closed -->","created_at":"2026-01-01T00:00:00Z"}]"""
                                : request.Path.EndsWith("/issues/42/events", StringComparison.Ordinal)
                                    ? """[{"event":"closed","actor":{"login":"github-actions[bot]"},"created_at":"2026-01-02T00:00:00Z"}]"""
                                    : "[]";
            await JsonAsync(context, body);
        });
        var result = await tool.ExecuteAsync(
            """{"action":"edited","pull_request":{"number":42},"changes":{"body":{"from":"old"}}}""",
            server.Address, TestContext.Current.CancellationToken, command: "pr");

        Assert.True(result.ExitCode == 0, result.Output);
        var writes = server.Requests.Where(request => request.Method == "PATCH" ||
                                                      request.Method == "POST" && request.Path.EndsWith("/comments", StringComparison.Ordinal)).ToArray();
        Assert.Equal(new[] { "PATCH", "POST", "POST", "POST" }, writes.Select(request => request.Method));
        Assert.Contains("references approved issue repo#7", writes[1].Body);
    }

    [Fact]
    public async Task Gate_LaterLinkedIssueReadFails_DoesNotWrite()
    {
        var graph = Graph.Replace("\"nodes\":[]",
            "\"nodes\":[{\"number\":1,\"repository\":{\"name\":\"repo\",\"owner\":{\"login\":\"owner\"}}},{\"number\":2,\"repository\":{\"name\":\"repo\",\"owner\":{\"login\":\"owner\"}}}]",
            StringComparison.Ordinal);
        await using var server = await GitHubLoopbackServer.StartAsync(async (context, request) =>
        {
            if (request.Path.EndsWith("/issues/2", StringComparison.Ordinal))
            {
                context.Response.StatusCode = 500;
                await JsonAsync(context, "{}");

                return;
            }

            var body = request.Path.EndsWith("/pulls/42", StringComparison.Ordinal)
                ? Pull
                : request.Path.EndsWith("/files", StringComparison.Ordinal)
                    ? """[{"filename":"docs/a.md"}]"""
                    : request.Path.EndsWith("/graphql", StringComparison.Ordinal)
                        ? graph
                        : request.Path.EndsWith("/issues/1", StringComparison.Ordinal)
                            ? """{"state":"open","assignees":[],"labels":[{"name":"help wanted"}]}"""
                            : "[]";
            await JsonAsync(context, body);
        });
        var result = await RunAsync(server.Address);
        Assert.NotEqual(0, result.ExitCode);
        Assert.DoesNotContain(server.Requests, request => request.Method == "PATCH" ||
                                                          request.Method == "POST" && request.Path.EndsWith("/comments", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Gate_HistoryReadFailsAfterLinkedIssueReads_DoesNotWrite()
    {
        var graph = Graph.Replace("\"nodes\":[]",
            "\"nodes\":[{\"number\":1,\"repository\":{\"name\":\"repo\",\"owner\":{\"login\":\"owner\"}}}]",
            StringComparison.Ordinal);
        await using var server = await GitHubLoopbackServer.StartAsync(async (context, request) =>
        {
            if (request.Path.EndsWith("/issues/42/events", StringComparison.Ordinal))
            {
                context.Response.StatusCode = 500;
                await JsonAsync(context, "{}");

                return;
            }

            var body = request.Path.EndsWith("/pulls/42", StringComparison.Ordinal)
                ? Pull
                : request.Path.EndsWith("/files", StringComparison.Ordinal)
                    ? """[{"filename":"src/a.cs"}]"""
                    : request.Path.EndsWith("/graphql", StringComparison.Ordinal)
                        ? graph
                        : request.Path.EndsWith("/issues/1", StringComparison.Ordinal)
                            ? """{"state":"open","assignees":[],"labels":[]}"""
                            : "[]";
            await JsonAsync(context, body);
        });

        var result = await RunAsync(server.Address);
        Assert.NotEqual(0, result.ExitCode);
        Assert.Contains(server.Requests, request => request.Method == "GET" && request.Path.EndsWith("/issues/1/comments", StringComparison.Ordinal));
        Assert.Contains(server.Requests, request => request.Method == "GET" && request.Path.EndsWith("/issues/42/events", StringComparison.Ordinal));
        Assert.DoesNotContain(server.Requests, request => request.Method != "GET" && !request.Path.EndsWith("/graphql", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("docs/a.md", "docs/old.md", false)]
    [InlineData("lang/en.json", "lang/old.json", false)]
    [InlineData("docs/a.md", "src/a.cs", true)]
    [InlineData("src/a.cs", "docs/a.md", true)]
    public async Task Gate_RenamedPaths_ChecksBothSides(string path, string previous, bool closes)
    {
        await using var server = await GitHubLoopbackServer.StartAsync(async (context, request) =>
        {
            var body = request.Path.EndsWith("/pulls/42", StringComparison.Ordinal) ? Pull :
                request.Path.EndsWith("/files", StringComparison.Ordinal) ? JsonSerializer.Serialize(new[] { new { filename = path, previous_filename = previous } }) :
                request.Path.EndsWith("/graphql", StringComparison.Ordinal) ? Graph : "[]";
            await JsonAsync(context, body);
        });
        var result = await RunAsync(server.Address);
        Assert.True(result.ExitCode == 0, result.Output);
        Assert.Equal(closes ? 1 : 0, server.Requests.Count(r => r.Method == "PATCH"));
        Assert.Equal(closes ? 1 : 0, server.Requests.Count(r => r.Method == "POST" && r.Path.EndsWith("/comments", StringComparison.Ordinal)));
    }

    [Theory]
    [InlineData("MEMBER", "User")]
    [InlineData("NONE", "Bot")]
    public async Task Gate_TrustedOrBotAuthor_DoesNotWrite(string association, string type)
    {
        await using var server = await GitHubLoopbackServer.StartAsync((context, request) =>
            JsonAsync(context, request.Path.EndsWith("/graphql", StringComparison.Ordinal) ? Graph :
                request.Path.EndsWith("/comments", StringComparison.Ordinal) ? "[]" :
                Pull.Replace("\"NONE\"", $"\"{association}\"", StringComparison.Ordinal)
                    .Replace("\"User\"", $"\"{type}\"", StringComparison.Ordinal)), association);
        var result = await RunAsync(server.Address);
        Assert.True(result.ExitCode == 0, result.Output);
        Assert.All(server.Requests, request => Assert.True(request.Method == "GET" || request.Path.EndsWith("/graphql", StringComparison.Ordinal)));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Graph_CursorCycle_StopsBeforeWrites(bool twoCursors)
    {
        var count = 0;
        await using var server = await GitHubLoopbackServer.StartAsync(async (context, request) =>
        {
            if (request.Path.EndsWith("/graphql", StringComparison.Ordinal))
            {
                count++;
                var cursor = twoCursors && count == 2 ? "b" : "a";
                await JsonAsync(context, Graph.Replace("\"hasNextPage\":false,\"endCursor\":null",
                    $"\"hasNextPage\":true,\"endCursor\":\"{cursor}\"", StringComparison.Ordinal));

                return;
            }

            await JsonAsync(context, request.Path.EndsWith("/files", StringComparison.Ordinal) ? """[{"filename":"src/a.cs"}]""" :
                request.Path.EndsWith("/comments", StringComparison.Ordinal) ? "[]" : Pull);
        });
        var result = await RunAsync(new Uri(server.Address, "enterprise/api/v3/"));
        Assert.NotEqual(0, result.ExitCode);
        Assert.Equal(twoCursors ? 3 : 2, count);
        Assert.All(server.Requests, request =>
        {
            if (request.Path.EndsWith("/graphql", StringComparison.Ordinal))
            {
                Assert.Equal("/enterprise/api/graphql", request.Path);
            }
            else
            {
                Assert.StartsWith("/enterprise/api/v3/", request.Path);
            }
        });
        Assert.DoesNotContain(server.Requests, request => request.Method == "PATCH" ||
                                                          request.Method == "POST" && request.Path.EndsWith("/comments", StringComparison.Ordinal));
        Assert.DoesNotContain("test-secret", result.Output);
    }

    [Fact]
    public async Task Gate_CloseFails_RetryReusesMatchingComment()
    {
        string? body = null;
        var closes = 0;
        await using var server = await GitHubLoopbackServer.StartAsync(async (context, request) =>
        {
            if (request.Method == "POST" && request.Path.EndsWith("/comments", StringComparison.Ordinal))
            {
                body = JsonDocument.Parse(request.Body).RootElement.GetProperty("body").GetString();
                await JsonAsync(context, "{}");

                return;
            }

            if (request.Method == "PATCH")
            {
                closes++;
                if (closes == 1) context.Response.StatusCode = 500;
                await JsonAsync(context, "{}");

                return;
            }

            var response = request.Path.EndsWith("/pulls/42", StringComparison.Ordinal)
                ? Pull
                : request.Path.EndsWith("/files", StringComparison.Ordinal)
                    ? """[{"filename":"src/a.cs"}]"""
                    : request.Path.EndsWith("/graphql", StringComparison.Ordinal)
                        ? Graph
                        : request.Path.EndsWith("/comments", StringComparison.Ordinal) && body is not null
                            ? JsonSerializer.Serialize(new[] { new { user = new { login = "github-actions[bot]" }, body, created_at = "2026-01-02T00:00:00Z" } })
                            : "[]";
            await JsonAsync(context, response);
        });
        var first = await RunAsync(server.Address);
        Assert.NotEqual(0, first.ExitCode);
        var second = await RunAsync(server.Address);
        Assert.True(second.ExitCode == 0, second.Output);
        Assert.Equal(1, server.Requests.Count(request => request.Method == "POST" && request.Path.EndsWith("/comments", StringComparison.Ordinal)));
        Assert.Equal(2, closes);
        Assert.Equal("PATCH", server.Requests.Last().Method);
    }

    [Theory]
    [InlineData("reopened")]
    [InlineData("equal")]
    [InlineData("changed")]
    public async Task Gate_OldOrChangedComment_PostsAgainBeforeClosing(string scenario)
    {
        string? body = null;
        var run = 0;
        await using var server = await GitHubLoopbackServer.StartAsync(async (context, request) =>
        {
            if (request.Method == "POST" && request.Path.EndsWith("/comments", StringComparison.Ordinal))
            {
                body = JsonDocument.Parse(request.Body).RootElement.GetProperty("body").GetString();
                await JsonAsync(context, "{}");

                return;
            }

            if (request.Method == "PATCH")
            {
                await JsonAsync(context, "{}");

                return;
            }

            var response = request.Path.EndsWith("/pulls/42", StringComparison.Ordinal)
                ? Pull.Replace("\"main\"", run == 1 && scenario == "changed" ? "\"other\"" : "\"develop\"", StringComparison.Ordinal)
                : request.Path.EndsWith("/comments", StringComparison.Ordinal) && body is not null
                    ? JsonSerializer.Serialize(new[] { new { user = new { login = "github-actions[bot]" }, body, created_at = "2026-01-02T00:00:00Z" } })
                    : request.Path.EndsWith("/events", StringComparison.Ordinal) && run == 1 && scenario != "changed"
                        ? JsonSerializer.Serialize(new[] { new { @event = "reopened", created_at = scenario == "equal" ? "2026-01-02T00:00:00Z" : "2026-01-03T00:00:00Z" } })
                        : "[]";
            await JsonAsync(context, response);
        });
        var first = await RunAsync(server.Address);
        Assert.True(first.ExitCode == 0, first.Output);
        run = 1;
        var second = await RunAsync(server.Address);
        Assert.True(second.ExitCode == 0, second.Output);
        var writes = server.Requests.Where(request => request.Method == "PATCH" ||
                                                      request.Method == "POST" && request.Path.EndsWith("/comments", StringComparison.Ordinal)).ToArray();
        Assert.Equal(new[] { "POST", "PATCH", "POST", "PATCH" }, writes.Select(request => request.Method));
        if (scenario == "changed") Assert.Contains("`other`", writes[2].Body);
    }

    [Theory]
    [InlineData("comments", "GET")]
    [InlineData("comments", "POST")]
    [InlineData("events", "GET")]
    public async Task Gate_HistoryOrCommentFails_DoesNotClose(string endpoint, string method)
    {
        await using var server = await GitHubLoopbackServer.StartAsync(async (context, request) =>
        {
            if (request.Path.EndsWith("/" + endpoint, StringComparison.Ordinal) && request.Method == method)
            {
                context.Response.StatusCode = 500;
                await JsonAsync(context, "{}");

                return;
            }

            var response = request.Path.EndsWith("/pulls/42", StringComparison.Ordinal) ? Pull :
                request.Path.EndsWith("/files", StringComparison.Ordinal) ? """[{"filename":"src/a.cs"}]""" :
                request.Path.EndsWith("/graphql", StringComparison.Ordinal) ? Graph : "[]";
            await JsonAsync(context, response);
        });
        var result = await RunAsync(server.Address);
        Assert.NotEqual(0, result.ExitCode);
        Assert.DoesNotContain(server.Requests, request => request.Method == "PATCH");
        if (method == "GET") Assert.DoesNotContain(server.Requests, request => request.Method == "POST" && request.Path.EndsWith("/comments", StringComparison.Ordinal));
        Assert.DoesNotContain("test-secret", result.Output);
    }

    private Task<(int ExitCode, string Output)> RunAsync(Uri api)
        => tool.ExecuteAsync(Event, api, TestContext.Current.CancellationToken, command: "pr");

    private static async Task JsonAsync(HttpContext context, string json)
    {
        context.Response.ContentType = "application/json";
        await context.Response.WriteAsync(json);
    }
}