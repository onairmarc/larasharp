using System.Text.Json;
using Laravel.Tests.TestSupport;
using Microsoft.AspNetCore.Http;
using Xunit;

namespace Laravel.Tests;

[Collection("GitHub tool")]
public sealed class GitHubMergeQueueTests(GitHubToolFixture tool)
{
    private const string Event = """{"merge_group":{"head_ref":"refs/heads/gh-readonly-queue/main/pr-42-abcdef","head_sha":"abcdef"}}""";
    private const string Graph = """{"data":{"repository":{"pullRequest":{"mergeQueueEntry":{"enqueuer":{"login":"alice"}}}}}}""";

    [Theory]
    [InlineData("admin")]
    [InlineData("maintain")]
    public async Task Merge_AllowedRole_DoesNotWrite(string role)
    {
        await using var server = await GitHubLoopbackServer.StartAsync(async (context, request) =>
        {
            if (request.Path.EndsWith("/graphql", StringComparison.Ordinal))
            {
                await JsonAsync(context, Graph);
                return;
            }
            await JsonAsync(context, JsonSerializer.Serialize(new { role_name = role }));
        });
        var result = await RunAsync(Event, server.Address);
        Assert.True(result.ExitCode == 0, result.Output);
        Assert.Equal(2, server.Requests.Count);
    }

    [Fact]
    public async Task Merge_CancelFailure_RetryReusesCommentAndRefreshesRuns()
    {
        var comments = new List<string>();
        var active = new List<long> { 1, 2 };
        var failed = false;
        await using var server = await GitHubLoopbackServer.StartAsync(async (context, request) =>
        {
            if (request.Path.EndsWith("/graphql", StringComparison.Ordinal))
            {
                await JsonAsync(context, Graph);
            }
            else if (request.Path.EndsWith("/permission", StringComparison.Ordinal))
            {
                await JsonAsync(context, """{"role_name":"write"}""");
            }
            else if (request.Path.EndsWith("/actions/runs", StringComparison.Ordinal))
            {
                await JsonAsync(context, JsonSerializer.Serialize(new
                {
                    workflow_runs = active.Select(id => new { id, status = "in_progress", head_sha = "abcdef", @event = "merge_group" })
                }));
            }
            else if (request.Path.EndsWith("/comments", StringComparison.Ordinal) && request.Method == "GET")
            {
                await JsonAsync(context, JsonSerializer.Serialize(comments.Select(body => new { user = new { login = "github-actions[bot]" }, body })));
            }
            else if (request.Path.EndsWith("/comments", StringComparison.Ordinal))
            {
                using var json = JsonDocument.Parse(request.Body);
                comments.Add(json.RootElement.GetProperty("body").GetString()!);
                context.Response.StatusCode = 201;
                await JsonAsync(context, "{}");
            }
            else
            {
                var id = long.Parse(request.Path.Split('/')[^2]);
                if (id == 2 && !failed)
                {
                    failed = true;
                    context.Response.StatusCode = 500;
                    await JsonAsync(context, """{"message":"failed"}""");
                    return;
                }
                active.Remove(id);
                context.Response.StatusCode = 202;
            }
        });
        var first = await RunAsync(Event, server.Address);
        Assert.NotEqual(0, first.ExitCode);
        Assert.Equal(new long[] { 2 }, active);
        var second = await RunAsync(Event, server.Address);
        Assert.NotEqual(0, second.ExitCode);
        Assert.Empty(active);
        Assert.Single(comments);
        Assert.Contains("pr=42 head=abcdef enqueuer=alice", comments[0]);
        Assert.DoesNotContain("test-secret", first.Output);
        Assert.Equal(new[] { "/repos/owner/repo/actions/runs/1/cancel", "/repos/owner/repo/actions/runs/2/cancel",
            "/repos/owner/repo/actions/runs/2/cancel" }, server.Requests.Where(request => request.Path.EndsWith("/cancel", StringComparison.Ordinal))
            .Select(request => request.Path));
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("{")]
    [InlineData("""{"merge_group":{"head_ref":"not-a-queue-ref","head_sha":"abcdef"}}""")]
    [InlineData("""{"merge_group":{"head_ref":"refs/heads/pr-42-abcdef","head_sha":""}}""")]
    public async Task Merge_InvalidEvent_DoesNotCallGitHub(string json)
    {
        await using var server = await GitHubLoopbackServer.StartAsync((context, _) => JsonAsync(context, "{}"));
        var result = await RunAsync(json, server.Address);
        Assert.NotEqual(0, result.ExitCode);
        Assert.Empty(server.Requests);
    }

    [Fact]
    public async Task Merge_MultiplePages_ExcludesCurrentAndCompletedRuns()
    {
        await using var server = await GitHubLoopbackServer.StartAsync(async (context, request) =>
        {
            if (request.Path.EndsWith("/graphql", StringComparison.Ordinal))
            {
                await JsonAsync(context, Graph);
                return;
            }
            if (request.Path.EndsWith("/permission", StringComparison.Ordinal))
            {
                await JsonAsync(context, """{"role_name":"write"}""");
                return;
            }
            if (request.Path.EndsWith("/actions/runs", StringComparison.Ordinal))
            {
                if (!context.Request.Query.ContainsKey("page"))
                {
                    context.Response.Headers.Link = $"<{context.Request.Scheme}://{context.Request.Host}{context.Request.Path}?page=2>; rel=\"next\"";
                    await JsonAsync(context, """{"workflow_runs":[{"id":1,"status":"in_progress","event":"merge_group","head_sha":"abcdef"}]}""");
                    return;
                }
                await JsonAsync(context, """{"workflow_runs":[{"id":2,"status":"completed","event":"merge_group","head_sha":"abcdef"},{"id":3,"status":"queued","event":"merge_group","head_sha":"abcdef"}]}""");
                return;
            }
            if (request.Method == "GET")
            {
                await JsonAsync(context, "[]");
                return;
            }
            context.Response.StatusCode = request.Path.EndsWith("/cancel", StringComparison.Ordinal) ? 202 : 201;
            await JsonAsync(context, "{}");
        });
        var result = await tool.ExecuteAsync(Event, server.Address, TestContext.Current.CancellationToken, command: "merge", runId: "1");
        Assert.NotEqual(0, result.ExitCode);
        var requests = server.Requests.ToArray();
        Assert.Equal(2, requests.Count(request => request.Path.EndsWith("/actions/runs", StringComparison.Ordinal)));
        Assert.Equal("/repos/owner/repo/actions/runs/3/cancel", Assert.Single(requests, request => request.Path.EndsWith("/cancel", StringComparison.Ordinal)).Path);
        Assert.True(Array.FindIndex(requests, request => request.Path.EndsWith("/comments", StringComparison.Ordinal) && request.Method == "POST") <
            Array.FindIndex(requests, request => request.Path.EndsWith("/cancel", StringComparison.Ordinal)));
    }

    [Theory]
    [InlineData("graphql", "read merge queue enqueuer")]
    [InlineData("role", "read repository role")]
    [InlineData("runs", "read workflow runs")]
    [InlineData("comments", "read comments")]
    [InlineData("post", "create rejection comment")]
    [InlineData("cancel", "cancel workflow run")]
    public async Task Merge_ApiFailure_StopsLaterWritesAndLogsOnce(string failure, string operation)
    {
        await using var server = await GitHubLoopbackServer.StartAsync(async (context, request) =>
        {
            var stage = "cancel";
            if (request.Path.EndsWith("/graphql", StringComparison.Ordinal)) stage = "graphql";
            else if (request.Path.EndsWith("/permission", StringComparison.Ordinal)) stage = "role";
            else if (request.Path.EndsWith("/actions/runs", StringComparison.Ordinal)) stage = "runs";
            else if (request.Path.EndsWith("/comments", StringComparison.Ordinal))
            {
                stage = request.Method == "GET" ? "comments" : "post";
            }
            if (stage == failure)
            {
                context.Response.StatusCode = 500;
                await JsonAsync(context, """{"message":"test-secret"}""");
                return;
            }
            switch (stage)
            {
                case "graphql": await JsonAsync(context, Graph); break;
                case "role": await JsonAsync(context, """{"role_name":"write"}"""); break;
                case "runs":
                    await JsonAsync(context, """{"workflow_runs":[{"id":7,"status":"queued","event":"merge_group","head_sha":"abcdef"},{"id":8,"status":"queued","event":"merge_group","head_sha":"abcdef"}]}""");
                    break;
                case "comments": await JsonAsync(context, "[]"); break;
                default:
                    context.Response.StatusCode = stage == "post" ? 201 : 202;
                    await JsonAsync(context, "{}");
                    break;
            }
        });
        var result = await RunAsync(Event, server.Address);
        Assert.NotEqual(0, result.ExitCode);
        Assert.Equal(1, result.Output.Split(operation, StringSplitOptions.None).Length - 1);
        Assert.Contains("pull request 42", result.Output);
        Assert.DoesNotContain("test-secret", result.Output);
        var requests = server.Requests.ToArray();
        if (failure is "graphql" or "role" or "runs" or "comments")
        {
            Assert.DoesNotContain(requests, request => request.Path.EndsWith("/cancel", StringComparison.Ordinal) ||
                request.Path.EndsWith("/comments", StringComparison.Ordinal) && request.Method == "POST");
        }
        if (failure == "post") Assert.DoesNotContain(requests, request => request.Path.EndsWith("/cancel", StringComparison.Ordinal));
        if (failure == "cancel")
        {
            Assert.Contains("workflow run 7", result.Output);
            Assert.Single(requests, request => request.Path.EndsWith("/cancel", StringComparison.Ordinal));
        }
    }

    [Fact]
    public async Task Merge_DifferentHead_PostsNewComment()
    {
        var comments = new List<string>();
        await using var server = await GitHubLoopbackServer.StartAsync(async (context, request) =>
        {
            if (request.Path.EndsWith("/graphql", StringComparison.Ordinal)) await JsonAsync(context, Graph);
            else if (request.Path.EndsWith("/permission", StringComparison.Ordinal)) await JsonAsync(context, """{"role_name":"read"}""");
            else if (request.Path.EndsWith("/actions/runs", StringComparison.Ordinal)) await JsonAsync(context, """{"workflow_runs":[]}""");
            else if (request.Method == "GET")
            {
                await JsonAsync(context, JsonSerializer.Serialize(comments.Select(body => new { user = new { login = "github-actions[bot]" }, body })));
            }
            else
            {
                using var json = JsonDocument.Parse(request.Body);
                comments.Add(json.RootElement.GetProperty("body").GetString()!);
                context.Response.StatusCode = 201;
                await JsonAsync(context, "{}");
            }
        });
        Assert.NotEqual(0, (await RunAsync(Event, server.Address)).ExitCode);
        var changed = Event.Replace("abcdef", "123abc", StringComparison.Ordinal);
        Assert.NotEqual(0, (await RunAsync(changed, server.Address)).ExitCode);
        Assert.Equal(2, comments.Count);
        Assert.Contains("head=abcdef", comments[0]);
        Assert.Contains("head=123abc", comments[1]);
    }

    [Theory]
    [InlineData("runs", false)]
    [InlineData("runs", true)]
    [InlineData("comments", false)]
    [InlineData("comments", true)]
    public async Task Merge_UnsafePagination_StopsWithoutWrites(string stage, bool crossOrigin)
    {
        await using var other = await GitHubLoopbackServer.StartAsync((context, _) => JsonAsync(context, "{}"));
        await using var server = await GitHubLoopbackServer.StartAsync(async (context, request) =>
        {
            if (request.Path.EndsWith("/graphql", StringComparison.Ordinal))
            {
                await JsonAsync(context, Graph);
                return;
            }
            if (request.Path.EndsWith("/permission", StringComparison.Ordinal))
            {
                await JsonAsync(context, """{"role_name":"read"}""");
                return;
            }
            var isRuns = request.Path.EndsWith("/actions/runs", StringComparison.Ordinal);
            if (isRuns == (stage == "runs"))
            {
                var next = crossOrigin ? new Uri(other.Address, "stolen").ToString() : context.Request.Path + context.Request.QueryString;
                context.Response.Headers.Link = $"<{next}>; rel=\"next\"";
            }
            await JsonAsync(context, isRuns ? """{"workflow_runs":[]}""" : "[]");
        });
        var result = await RunAsync(Event, server.Address);
        Assert.NotEqual(0, result.ExitCode);
        Assert.Empty(other.Requests);
        Assert.DoesNotContain(server.Requests, request => request.Path.EndsWith("/cancel", StringComparison.Ordinal) ||
            request.Path.EndsWith("/comments", StringComparison.Ordinal) && request.Method == "POST");
        Assert.DoesNotContain("test-secret", result.Output);
    }

    [Fact]
    public async Task Merge_GraphqlCrossOriginRedirect_DoesNotSendCredentials()
    {
        await using var other = await GitHubLoopbackServer.StartAsync((context, _) => JsonAsync(context, "{}"));
        await using var server = await GitHubLoopbackServer.StartAsync((context, _) =>
        {
            context.Response.StatusCode = 307;
            context.Response.Headers.Location = new Uri(other.Address, "graphql").ToString();
            return Task.CompletedTask;
        });
        var result = await RunAsync(Event, server.Address);
        Assert.NotEqual(0, result.ExitCode);
        Assert.Empty(other.Requests);
        Assert.DoesNotContain("test-secret", result.Output);
    }

    [Fact]
    public async Task Merge_BotMarkerOnLaterPage_ReusesComment()
    {
        await using var server = await GitHubLoopbackServer.StartAsync(async (context, request) =>
        {
            if (request.Path.EndsWith("/graphql", StringComparison.Ordinal)) await JsonAsync(context, Graph);
            else if (request.Path.EndsWith("/permission", StringComparison.Ordinal)) await JsonAsync(context, """{"role_name":"read"}""");
            else if (request.Path.EndsWith("/actions/runs", StringComparison.Ordinal)) await JsonAsync(context, """{"workflow_runs":[]}""");
            else if (!context.Request.Query.ContainsKey("page"))
            {
                context.Response.Headers.Link = $"<{context.Request.Scheme}://{context.Request.Host}{context.Request.Path}?page=2>; rel=\"next\"";
                await JsonAsync(context, "[]");
            }
            else
            {
                await JsonAsync(context, """[{"user":{"login":"github-actions[bot]"},"body":"<!-- merge-queue:rejected pr=42 head=abcdef enqueuer=alice -->"}]""");
            }
        });
        var result = await RunAsync(Event, server.Address);
        Assert.NotEqual(0, result.ExitCode);
        Assert.Equal(2, server.Requests.Count(request => request.Path.EndsWith("/comments", StringComparison.Ordinal)));
        Assert.DoesNotContain(server.Requests, request => request.Path.EndsWith("/comments", StringComparison.Ordinal) && request.Method == "POST");
    }

    private Task<(int ExitCode, string Output)> RunAsync(string json, Uri api)
        => tool.ExecuteAsync(json, api, TestContext.Current.CancellationToken, command: "merge");

    private static async Task JsonAsync(HttpContext context, string json)
    {
        context.Response.ContentType = "application/json";
        await context.Response.WriteAsync(json);
    }
}
