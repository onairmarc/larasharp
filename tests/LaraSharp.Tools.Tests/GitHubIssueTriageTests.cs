using System.Text.Json;
using LaraSharp.Tools.Tests.TestSupport;
using Microsoft.AspNetCore.Http;
using Xunit;

namespace LaraSharp.Tools.Tests;

[Collection("GitHub tool")]
public sealed class GitHubIssueTriageTests(GitHubToolFixture tool)
{
    private const string Opened = """{"action":"opened","issue":{"number":42}}""";
    private const string Issue = """{"number":42,"body":"### Platform\n\nLinux, macOS, Windows","user":{"login":"person","type":"User"},"author_association":"NONE"}""";

    [Theory]
    [InlineData("{}")]
    [InlineData("""{"action":"opened"}""")]
    [InlineData("""{"action":"opened","issue":{}}""")]
    [InlineData("""{"action":"closed","issue":{"number":42}}""")]
    public async Task Triage_IgnoredEvent_DoesNotCallGitHub(string json)
    {
        await using var server = await GitHubLoopbackServer.StartAsync(RespondAsync);
        var result = await tool.ExecuteAsync(json, server.Address, TestContext.Current.CancellationToken);
        Assert.Equal(0, result.ExitCode);
        Assert.Empty(server.Requests);
    }

    [Fact]
    public async Task Triage_MalformedEvent_FailsWithoutRequests()
    {
        await using var server = await GitHubLoopbackServer.StartAsync(RespondAsync);
        var result = await tool.ExecuteAsync("{", server.Address, TestContext.Current.CancellationToken);
        Assert.NotEqual(0, result.ExitCode);
        Assert.Empty(server.Requests);
        Assert.DoesNotContain("test-secret", result.Output);
    }

    [Theory]
    [InlineData(null, "test-secret")]
    [InlineData("owner", "test-secret")]
    [InlineData("owner/repo/extra", "test-secret")]
    [InlineData("/repo", "test-secret")]
    [InlineData("owner/repo", null)]
    [InlineData("owner/repo", "")]
    public async Task Triage_InvalidSettings_FailsWithoutRequests(string? repository, string? token)
    {
        await using var server = await GitHubLoopbackServer.StartAsync(RespondAsync);
        var result = await tool.ExecuteAsync(Opened, server.Address, TestContext.Current.CancellationToken, repository, token);
        Assert.NotEqual(0, result.ExitCode);
        Assert.Empty(server.Requests);
    }

    [Fact]
    public async Task Triage_UntrustedAuthor_WritesPlatformLabelsInFormOrder()
    {
        await using var server = await GitHubLoopbackServer.StartAsync(RespondAsync);
        var result = await tool.ExecuteAsync(Opened, server.Address, TestContext.Current.CancellationToken);
        Assert.True(result.ExitCode == 0, result.Output);
        var requests = server.Requests.ToArray();
        Assert.Equal(7, requests.Length);
        Assert.All(requests, request => Assert.Contains("test-secret", request.Authorization));
        Assert.Equal(new[] { "os: linux", "os: mac", "os: windows", "needs triage" },
            requests.Where(request => request.Method == "POST" && !request.Path.EndsWith("/graphql", StringComparison.Ordinal))
                .Select(request => JsonDocument.Parse(request.Body).RootElement[0].GetString()));
    }

    [Fact]
    public async Task Triage_StaleTrustedEvent_UsesLiveAssociation()
    {
        await using var server = await GitHubLoopbackServer.StartAsync(RespondAsync);
        var issueEvent = """{"action":"opened","issue":{"number":42,"author_association":"OWNER"}}""";
        var result = await tool.ExecuteAsync(issueEvent, server.Address, TestContext.Current.CancellationToken);
        Assert.True(result.ExitCode == 0, result.Output);
        Assert.Contains(server.Requests, request => request.Path.EndsWith("/labels", StringComparison.Ordinal) &&
                                                    request.Method == "POST" && request.Body.Contains("needs triage", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("Bot", "NONE", "read")]
    [InlineData("User", "OWNER", "read")]
    [InlineData("User", "MEMBER", "read")]
    [InlineData("User", "COLLABORATOR", "read")]
    [InlineData("User", "NONE", "admin")]
    [InlineData("User", "NONE", "write")]
    public async Task Triage_TrustedAuthor_SkipsNeedsTriage(string type, string association, string permission)
    {
        await using var server = await GitHubLoopbackServer.StartAsync(async (context, request) =>
        {
            if (request.Path.EndsWith("/issues/42", StringComparison.Ordinal))
            {
                await JsonAsync(context, $$"""{"number":42,"body":"","user":{"login":"person","type":"{{type}}"},"author_association":"{{association}}"}""");
            }
            else
            {
                await JsonAsync(context, $$"""{"permission":"{{permission}}"}""");
            }
        }, association);
        var result = await tool.ExecuteAsync(Opened, server.Address, TestContext.Current.CancellationToken);
        Assert.True(result.ExitCode == 0, result.Output);
        Assert.DoesNotContain(server.Requests, request => request.Method == "POST" && !request.Path.EndsWith("/graphql", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("issue")]
    [InlineData("permission")]
    [InlineData("write")]
    public async Task Triage_ApiFailure_StopsWrites(string failure)
    {
        await using var server = await GitHubLoopbackServer.StartAsync(async (context, request) =>
        {
            if ((failure == "issue" && request.Path.EndsWith("/issues/42", StringComparison.Ordinal)) ||
                (failure == "permission" && request.Path.EndsWith("/permission", StringComparison.Ordinal)) ||
                (failure == "write" && request.Method == "POST"))
            {
                context.Response.StatusCode = failure == "issue" ? 404 : 500;
                await JsonAsync(context, """{"message":"private-response-and-test-secret"}""");

                return;
            }

            await RespondAsync(context, request);
        });
        var result = await tool.ExecuteAsync(Opened, server.Address, TestContext.Current.CancellationToken);
        Assert.Equal(failure == "issue" ? 0 : 1, result.ExitCode);

        if (failure != "issue")
        {
            Assert.Contains("Failure type:", result.Output);
            Assert.Contains("HTTP status: 500", result.Output);
        }

        Assert.Equal(failure == "write" ? 1 : 0,
            server.Requests.Count(request => request.Method == "POST" && !request.Path.EndsWith("/graphql", StringComparison.Ordinal)));
        Assert.DoesNotContain("test-secret", result.Output);
        Assert.DoesNotContain("private-response", result.Output);
    }

    [Theory]
    [InlineData("""{"data":{"repository":{"issue":{}}}}""")]
    [InlineData("""{"errors":[{"message":"failure"}],"data":null}""")]
    public async Task Triage_AuthorAssociationReadFails_DoesNotWrite(string graph)
    {
        await using var server = await GitHubLoopbackServer.StartAsync(async (context, request) =>
        {
            if (request.Path.EndsWith("/graphql", StringComparison.Ordinal))
            {
                await JsonAsync(context, graph);

                return;
            }

            await RespondAsync(context, request);
        }, handleAuthorAssociation: false);
        var result = await tool.ExecuteAsync(Opened, server.Address, TestContext.Current.CancellationToken);
        Assert.NotEqual(0, result.ExitCode);
        Assert.DoesNotContain(server.Requests, request => request.Method == "POST" && !request.Path.EndsWith("/graphql", StringComparison.Ordinal));
        Assert.DoesNotContain("test-secret", result.Output);
    }

    [Theory]
    [InlineData("relative")]
    [InlineData("absolute")]
    public async Task Triage_SameOriginRedirect_Follows(string kind)
    {
        GitHubLoopbackServer? server = null;
        server = await GitHubLoopbackServer.StartAsync(async (context, request) =>
        {
            if (request.Path.EndsWith("/issues/42", StringComparison.Ordinal))
            {
                context.Response.StatusCode = 302;
                context.Response.Headers.Location = kind == "relative" ? "/redirected" : new Uri(server!.Address, "/redirected").ToString();

                return;
            }

            if (request.Path == "/redirected")
            {
                await JsonAsync(context, Issue);

                return;
            }

            await RespondAsync(context, request);
        });

        await using (server)
        {
            var result = await tool.ExecuteAsync(Opened, server.Address, TestContext.Current.CancellationToken);
            Assert.True(result.ExitCode == 0, result.Output);
            Assert.Contains(server.Requests, request => request.Path == "/redirected");
        }
    }

    [Fact]
    public async Task Triage_RedirectExhaustion_StopsWrites()
    {
        await using var server = await GitHubLoopbackServer.StartAsync((context, _) =>
        {
            context.Response.StatusCode = 302;
            context.Response.Headers.Location = "/again";

            return Task.CompletedTask;
        });
        var result = await tool.ExecuteAsync(Opened, server.Address, TestContext.Current.CancellationToken);
        Assert.NotEqual(0, result.ExitCode);
        Assert.Equal(4, server.Requests.Count);
        Assert.DoesNotContain(server.Requests, request => request.Method == "POST");
    }

    [Theory]
    [InlineData("host")]
    [InlineData("port")]
    [InlineData("scheme")]
    public async Task Triage_CrossOriginRedirect_RejectsBeforeSendingCredentials(string kind)
    {
        await using var other = await GitHubLoopbackServer.StartAsync(RespondAsync);
        GitHubLoopbackServer? server = null;
        server = await GitHubLoopbackServer.StartAsync((context, _) =>
        {
            var target = kind switch
            {
                "host" => new UriBuilder(server!.Address) { Host = "localhost" }.Uri,
                "port" => other.Address,
                _ => new UriBuilder(server!.Address) { Scheme = "https" }.Uri
            };
            context.Response.StatusCode = 302;
            context.Response.Headers.Location = target.ToString();

            return Task.CompletedTask;
        });

        await using (server)
        {
            var result = await tool.ExecuteAsync(Opened, server.Address, TestContext.Current.CancellationToken);
            Assert.NotEqual(0, result.ExitCode);
            Assert.Empty(other.Requests);
            Assert.Single(server.Requests);
            Assert.DoesNotContain("test-secret", result.Output);
        }
    }

    [Fact]
    public async Task Triage_WriteRedirectToDifferentOrigin_StopsLaterWrites()
    {
        await using var other = await GitHubLoopbackServer.StartAsync(RespondAsync);
        await using var server = await GitHubLoopbackServer.StartAsync(async (context, request) =>
        {
            if (request.Method == "POST")
            {
                context.Response.StatusCode = 307;
                context.Response.Headers.Location = other.Address.ToString();

                return;
            }

            await RespondAsync(context, request);
        });
        var result = await tool.ExecuteAsync(Opened, server.Address, TestContext.Current.CancellationToken);
        Assert.NotEqual(0, result.ExitCode);
        Assert.Single(server.Requests, request => request.Method == "POST" && !request.Path.EndsWith("/graphql", StringComparison.Ordinal));
        Assert.Empty(other.Requests);
        Assert.DoesNotContain("test-secret", result.Output);
    }

    [Fact]
    public async Task Triage_EnterpriseUrl_PreservesPrefix()
    {
        await using var server = await GitHubLoopbackServer.StartAsync(RespondAsync);
        var result = await tool.ExecuteAsync(Opened, new Uri(server.Address, "enterprise/api/v3/"), TestContext.Current.CancellationToken);
        Assert.True(result.ExitCode == 0, result.Output);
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
    }

    private static Task RespondAsync(HttpContext context, GitHubRequest request)
    {
        var json = request.Method == "POST" ? "[]" :
            request.Path.EndsWith("/permission", StringComparison.Ordinal) ? """{"permission":"read"}""" : Issue;

        return JsonAsync(context, json);
    }

    private static async Task JsonAsync(HttpContext context, string json)
    {
        context.Response.ContentType = "application/json";
        await context.Response.WriteAsync(json);
    }
}