using System.Text.Json;
using LaraSharp.Tools.Tests.TestSupport;
using Microsoft.AspNetCore.Http;
using Xunit;

namespace LaraSharp.Tools.Tests;

[Collection("GitHub tool")]
public sealed class GitHubIssueAssignmentTests(GitHubToolFixture tool)
{
    private const string Assigned = """{"action":"assigned","issue":{"number":42}}""";
    private const string Issue = """{"number":42,"assignees":[{"login":"alice"}],"labels":[{"name":"help wanted"},{"name":"claimed"}]}""";
    private const string Stale = """[{"user":{"login":"github-actions[bot]"},"body":"<!-- pr-gate:claim pr=1 author=bob -->"}]""";
    private const string Valid = """[{"user":{"login":"github-actions[bot]"},"body":"<!-- pr-gate:claim pr=2 author=alice -->\nClaim"}]""";

    [Theory]
    [InlineData("{}")]
    [InlineData("""{"action":"opened","issue":{"number":42}}""")]
    [InlineData("""{"action":"assigned","issue":{}}""")]
    public async Task Assignment_IgnoredEvent_DoesNotCallGitHub(string json)
    {
        await using var server = await GitHubLoopbackServer.StartAsync((context, _) => JsonAsync(context, Issue));
        var result = await RunAsync(json, server.Address);
        Assert.Equal(0, result.ExitCode);
        Assert.Empty(server.Requests);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Assignment_NoAssigneesOrMissingIssue_DoesNotWrite(bool missing)
    {
        await using var server = await GitHubLoopbackServer.StartAsync((context, _) =>
        {
            context.Response.StatusCode = missing ? 404 : 200;

            return JsonAsync(context, """{"number":42,"assignees":[],"labels":[{"name":"help wanted"},{"name":"claimed"}]}""");
        });
        var result = await RunAsync(Assigned, server.Address);
        Assert.True(result.ExitCode == 0, result.Output);
        Assert.Single(server.Requests);
        Assert.DoesNotContain(server.Requests, request => request.Method == "DELETE");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Assignment_MultiplePages_PreservesAssignedClaimAndEnterprisePrefix(bool enterprise)
    {
        GitHubLoopbackServer? server = null;
        server = await GitHubLoopbackServer.StartAsync(async (context, request) =>
        {
            if (request.Method == "DELETE")
            {
                await JsonAsync(context, "[]");
            }
            else if (request.Path.EndsWith("/comments", StringComparison.Ordinal))
            {
                if (!context.Request.Query.ContainsKey("page"))
                {
                    context.Response.Headers.Link = $"<{context.Request.Scheme}://{context.Request.Host}{context.Request.Path}?per_page=100&page=2>; rel=\"next\"";
                    await JsonAsync(context, Stale);
                }
                else
                {
                    await JsonAsync(context, Valid);
                }
            }
            else
            {
                await JsonAsync(context, Issue);
            }
        });

        await using (server)
        {
            var api = enterprise ? new Uri(server.Address, "enterprise/api/v3/") : server.Address;
            var result = await RunAsync(Assigned, api);
            Assert.True(result.ExitCode == 0, result.Output);
            var requests = server.Requests.ToArray();
            Assert.Equal(2, requests.Count(request => request.Path.EndsWith("/comments", StringComparison.Ordinal)));
            var removal = Assert.Single(requests, request => request.Method == "DELETE");
            Assert.EndsWith("/help wanted", Uri.UnescapeDataString(removal.Path));
            Assert.Equal("DELETE", requests[^1].Method);

            if (enterprise)
            {
                Assert.All(requests, request => Assert.StartsWith("/enterprise/api/v3/", request.Path));
            }
        }
    }

    [Fact]
    public async Task Assignment_ForgedAndUnrelatedMarkers_DoNotRemoveClaimed()
    {
        const string comments = """
                                [
                                  {"user":{"login":"person"},"body":"<!-- pr-gate:claim pr=1 author=bob -->"},
                                  {"user":{"login":"github-actions[bot]"},"body":"text\n<!-- pr-gate:claim pr=2 author=bob -->"},
                                  {"user":{"login":"github-actions[bot]"},"body":"<!-- pr-gate:claim pr=0 author=bob -->"},
                                  {"user":{"login":"github-actions[bot]"},"body":"<!-- pr-gate:claim issue=repo#42 author=bob -->"}
                                ]
                                """;
        await using var server = await GitHubLoopbackServer.StartAsync((context, request) =>
            JsonAsync(context, request.Method == "DELETE" ? "[]" : request.Path.EndsWith("/comments", StringComparison.Ordinal) ? comments : Issue));
        var result = await RunAsync(Assigned, server.Address);
        Assert.True(result.ExitCode == 0, result.Output);
        var removal = Assert.Single(server.Requests, request => request.Method == "DELETE");
        Assert.EndsWith("/help wanted", Uri.UnescapeDataString(removal.Path));
    }

    [Fact]
    public async Task Assignment_StaleClaimsAcrossPages_RemovesBothLabelsInOrder()
    {
        await using var server = await GitHubLoopbackServer.StartAsync(async (context, request) =>
        {
            if (request.Method == "DELETE")
            {
                await JsonAsync(context, "[]");
            }
            else if (request.Path.EndsWith("/comments", StringComparison.Ordinal))
            {
                if (!context.Request.Query.ContainsKey("page"))
                {
                    context.Response.Headers.Link = $"<{context.Request.Scheme}://{context.Request.Host}{context.Request.Path}?per_page=100&page=2>; rel=\"next\"";
                }

                await JsonAsync(context, Stale);
            }
            else
            {
                await JsonAsync(context, Issue);
            }
        });
        var result = await RunAsync(Assigned, server.Address);
        Assert.True(result.ExitCode == 0, result.Output);
        var requests = server.Requests.ToArray();
        Assert.Equal(2, requests.Count(request => request.Path.EndsWith("/comments", StringComparison.Ordinal)));
        Assert.Equal(new[] { "help wanted", "claimed" }, requests.Where(request => request.Method == "DELETE")
            .Select(request => Uri.UnescapeDataString(request.Path.Split('/').Last())));
        Assert.All(requests.Take(3), request => Assert.Equal("GET", request.Method));
    }

    [Theory]
    [InlineData("issue")]
    [InlineData("comments")]
    public async Task Assignment_ReadFailure_StopsBeforeWrites(string failure)
    {
        await using var server = await GitHubLoopbackServer.StartAsync(async (context, request) =>
        {
            if (failure == "issue" || request.Path.EndsWith("/comments", StringComparison.Ordinal))
            {
                context.Response.StatusCode = 500;
                await JsonAsync(context, """{"message":"failure"}""");

                return;
            }

            await JsonAsync(context, Issue);
        });
        var result = await RunAsync(Assigned, server.Address);
        Assert.NotEqual(0, result.ExitCode);
        Assert.DoesNotContain(server.Requests, request => request.Method == "DELETE");
        Assert.DoesNotContain("test-secret", result.Output);
    }

    [Fact]
    public async Task Assignment_MissingLabelDuringRemoval_Continues()
    {
        await using var server = await GitHubLoopbackServer.StartAsync(async (context, request) =>
        {
            if (request.Method == "DELETE")
            {
                context.Response.StatusCode = 404;
                await JsonAsync(context, """{"message":"not found"}""");

                return;
            }

            await JsonAsync(context, request.Path.EndsWith("/comments", StringComparison.Ordinal) ? Stale : Issue);
        });
        var result = await RunAsync(Assigned, server.Address);
        Assert.True(result.ExitCode == 0, result.Output);
        Assert.Equal(2, server.Requests.Count(request => request.Method == "DELETE"));
    }

    [Fact]
    public async Task Assignment_PartialFailure_RerunConvergesFromLiveState()
    {
        var labels = new List<string> { "help wanted", "claimed" };
        var fail = true;
        await using var server = await GitHubLoopbackServer.StartAsync(async (context, request) =>
        {
            if (request.Method == "DELETE")
            {
                var label = Uri.UnescapeDataString(request.Path.Split('/').Last());

                if (label == "claimed" && fail)
                {
                    fail = false;
                    context.Response.StatusCode = 500;
                    await JsonAsync(context, """{"message":"failure"}""");

                    return;
                }

                labels.Remove(label);
                await JsonAsync(context, "[]");

                return;
            }

            if (request.Path.EndsWith("/comments", StringComparison.Ordinal))
            {
                await JsonAsync(context, Stale);

                return;
            }

            await JsonAsync(context, JsonSerializer.Serialize(new
            {
                number = 42,
                assignees = new[] { new { login = "alice" } },
                labels = labels.Select(label => new { name = label })
            }));
        });
        var first = await RunAsync(Assigned, server.Address);
        Assert.NotEqual(0, first.ExitCode);
        Assert.Equal(new[] { "claimed" }, labels);
        Assert.DoesNotContain("test-secret", first.Output);
        var second = await RunAsync(Assigned, server.Address);
        Assert.True(second.ExitCode == 0, second.Output);
        Assert.Empty(labels);
        Assert.Equal(new[] { "help wanted", "claimed", "claimed" }, server.Requests.Where(request => request.Method == "DELETE")
            .Select(request => Uri.UnescapeDataString(request.Path.Split('/').Last())));
    }

    [Theory]
    [InlineData("self")]
    [InlineData("cycle")]
    [InlineData("cross-origin")]
    public async Task Assignment_UnsafePagination_StopsBeforeWrites(string kind)
    {
        await using var other = await GitHubLoopbackServer.StartAsync((context, _) => JsonAsync(context, "[]"));
        await using var server = await GitHubLoopbackServer.StartAsync(async (context, request) =>
        {
            if (!request.Path.EndsWith("/comments", StringComparison.Ordinal))
            {
                await JsonAsync(context, Issue);

                return;
            }

            var first = $"{context.Request.Scheme}://{context.Request.Host}{context.Request.Path}?per_page=100";
            var next = kind switch
            {
                "cross-origin" => new Uri(other.Address, "comments?page=2").ToString(),
                "cycle" when !context.Request.Query.ContainsKey("page") => first + "&page=2",
                _ => first
            };
            context.Response.Headers.Link = $"<{next}>; rel=\"next\"";
            await JsonAsync(context, Stale);
        });
        var result = await RunAsync(Assigned, server.Address);
        Assert.NotEqual(0, result.ExitCode);
        Assert.DoesNotContain(server.Requests, request => request.Method == "DELETE");
        Assert.Empty(other.Requests);
        Assert.Equal(kind == "cycle" ? 3 : 2, server.Requests.Count);
        Assert.DoesNotContain("test-secret", result.Output);
        Assert.DoesNotContain(other.Address.ToString(), result.Output);
    }

    private Task<(int ExitCode, string Output)> RunAsync(string json, Uri api)
        => tool.ExecuteAsync(json, api, TestContext.Current.CancellationToken, command: "assignment");

    private static async Task JsonAsync(HttpContext context, string json)
    {
        context.Response.ContentType = "application/json";
        await context.Response.WriteAsync(json);
    }
}