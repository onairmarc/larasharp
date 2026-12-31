using System.Text.Json;
using LaraSharp.Tools.Tests.TestSupport;
using Microsoft.AspNetCore.Http;
using Xunit;

namespace LaraSharp.Tools.Tests;

[Collection("GitHub tool")]
public sealed class GitHubReleaseSyncTests(GitHubToolFixture tool)
{
    private const string Sha = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";

    [Theory]
    [InlineData("0", "1")]
    [InlineData("1", "-1")]
    [InlineData("abc", "1")]
    public async Task InvalidNumbers_DoNotCallGitHub(string pull, string milestone)
    {
        await using var server = await GitHubLoopbackServer.StartAsync((_, _) => Task.CompletedTask);
        var result = await tool.ExecuteAsync("{}", server.Address, TestContext.Current.CancellationToken,
            command: "release-sync", arguments: [pull, milestone]);
        Assert.NotEqual(0, result.ExitCode);
        Assert.Empty(server.Requests);
    }

    [Theory]
    [InlineData("v1")]
    [InlineData("release/v1")]
    public async Task ValidRelease_UpdatesReleaseThenRuntimePull(string baseRef)
    {
        await using var server = await GitHubLoopbackServer.StartAsync(async (context, request) =>
        {
            string json;

            if (request.Method == "PATCH") json = "{}";
            else if (request.Path.EndsWith("/milestones/7", StringComparison.Ordinal)) json = """{"number":7,"state":"open"}""";
            else if (request.Path.EndsWith("/pulls/42", StringComparison.Ordinal))
            {
                json = JsonSerializer.Serialize(new
                {
                    number = 42, state = "open", @base = new { @ref = "main", sha = Sha },
                    body = $"https://github.com/owner/repo/compare/{baseRef}...v2 ([aaaa](https://github.com/owner/repo/commit/{Sha}))"
                });
            }
            else if (request.Path.Contains("/compare/", StringComparison.Ordinal))
            {
                json = JsonSerializer.Serialize(new { status = "ahead", commits = new[] { new { sha = Sha } } });
            }
            else if (request.Path.EndsWith("/pulls", StringComparison.Ordinal))
            {
                json = JsonSerializer.Serialize(new[]
                {
                    new
                    {
                        number = 3, merged_at = "2025-01-01T00:00:00Z",
                        merge_commit_sha = Sha, @base = new { @ref = "main" }
                    }
                });
            }
            else json = """[{"filename":"src/LaraSharp/Runtime.cs"}]""";

            context.Response.ContentType = "application/json";
            await context.Response.WriteAsync(json);
        });
        var result = await tool.ExecuteAsync("{}", server.Address, TestContext.Current.CancellationToken,
            command: "release-sync", arguments: ["42", "7"]);
        Assert.True(result.ExitCode == 0, result.Output);
        Assert.Contains(server.Requests, request => request.Path.Contains($"/compare/{baseRef}...", StringComparison.Ordinal) ||
                                                    request.Path.Contains($"/compare/{Uri.EscapeDataString(baseRef)}...", StringComparison.Ordinal));
        Assert.Equal(new[] { "/repos/owner/repo/issues/42", "/repos/owner/repo/issues/3" },
            server.Requests.Where(request => request.Method == "PATCH").Select(request => request.Path));
    }

    [Theory]
    [InlineData("docs/readme.md", "src/LaraSharp/Old.cs", true)]
    [InlineData("src/LaraSharp/New.cs", "docs/readme.md", true)]
    [InlineData("src/LaraSharp.Generators/Generator.cs", "", true)]
    [InlineData("src/LaraSharp.Analyzers/LinqQuerySyntaxAnalyzer.cs", "", true)]
    [InlineData("src/LaraSharp.Analyzers/README.md", "", false)]
    [InlineData("src/LaraSharp/Tests/Helper.cs", "", false)]
    [InlineData("src/LaraSharp/FooTests.cs", "", false)]
    [InlineData("src/LaraSharp/README.md", "", false)]
    [InlineData("src/LaraSharp.Generators/docs/guide.txt", "", false)]
    [InlineData("src/LaraSharp.Generators/README.md", "src/LaraSharp/Runtime.cs", true)]
    [InlineData("docs/readme.md", "src/LaraSharp.Tools/Program.cs", false)]
    [InlineData("site/index.html", "tests/LaraSharp.Tests/Helper.cs", false)]
    [InlineData("src/LaraSharp.ExampleApp/Program.cs", "", false)]
    public async Task ChangedPaths_SelectRuntimeIncludingRenames(string filename, string previous, bool selected)
    {
        await using var server = await GitHubLoopbackServer.StartAsync(async (context, request) =>
        {
            string json;

            if (request.Method == "PATCH") json = "{}";
            else if (request.Path.EndsWith("/milestones/7", StringComparison.Ordinal)) json = """{"state":"open"}""";
            else if (request.Path.EndsWith("/pulls/42", StringComparison.Ordinal))
            {
                json = JsonSerializer.Serialize(new
                {
                    number = 42, state = "open", @base = new { @ref = "main", sha = Sha },
                    body = $"https://github.com/owner/repo/compare/v1...v2 ([aaaa](https://github.com/owner/repo/commit/{Sha}))"
                });
            }
            else if (request.Path.Contains("/compare/", StringComparison.Ordinal))
                json = JsonSerializer.Serialize(new { status = "ahead", commits = new[] { new { sha = Sha } } });
            else if (request.Path.EndsWith("/pulls", StringComparison.Ordinal))
                json = JsonSerializer.Serialize(new[]
                {
                    new
                    {
                        number = 3, merged_at = "2025-01-01T00:00:00Z", merge_commit_sha = Sha,
                        @base = new { @ref = "main" }
                    }
                });
            else json = JsonSerializer.Serialize(new[] { new { filename, previous_filename = previous } });

            context.Response.ContentType = "application/json";
            await context.Response.WriteAsync(json);
        });
        var result = await tool.ExecuteAsync("{}", server.Address, TestContext.Current.CancellationToken,
            command: "release-sync", arguments: ["42", "7"]);
        Assert.True(result.ExitCode == 0, result.Output);
        var writes = server.Requests.Where(request => request.Method == "PATCH").Select(request => request.Path).ToArray();
        Assert.Contains("/repos/owner/repo/issues/42", writes);
        Assert.Equal(selected, writes.Contains("/repos/owner/repo/issues/3", StringComparer.Ordinal));
    }

    [Theory]
    [InlineData("missing")]
    [InlineData("foreign")]
    [InlineData("out-of-range")]
    [InlineData("ancestry")]
    [InlineData("read-error")]
    public async Task InvalidReads_DoNotWrite(string failure)
    {
        await using var server = await GitHubLoopbackServer.StartAsync(async (context, request) =>
        {
            string json;

            if (request.Path.EndsWith("/milestones/7", StringComparison.Ordinal)) json = """{"state":"open"}""";
            else if (request.Path.EndsWith("/pulls/42", StringComparison.Ordinal))
            {
                var owner = failure == "foreign" ? "other" : "owner";
                var body = $"https://github.com/owner/repo/compare/v1...v2 ([aaaa](https://github.com/{owner}/repo/commit/{Sha}))";
                if (failure == "missing") body = "invalid";
                json = JsonSerializer.Serialize(new { number = 42, state = "open", @base = new { @ref = "main", sha = Sha }, body });
            }
            else if (request.Path.Contains("/compare/", StringComparison.Ordinal))
            {
                if (failure == "read-error") context.Response.StatusCode = 500;
                var status = failure == "ancestry" ? "behind" : "ahead";
                var commit = failure == "out-of-range" ? new string('b', 40) : Sha;
                json = JsonSerializer.Serialize(new { status, commits = new[] { new { sha = commit } } });
            }
            else json = "[]";

            context.Response.ContentType = "application/json";
            await context.Response.WriteAsync(json);
        });
        var result = await tool.ExecuteAsync("{}", server.Address, TestContext.Current.CancellationToken,
            command: "release-sync", arguments: ["42", "7"]);
        Assert.NotEqual(0, result.ExitCode);
        Assert.DoesNotContain(server.Requests, request => request.Method == "PATCH");
        Assert.DoesNotContain("test-secret", result.Output);
        Assert.Contains("Failure type:", result.Output);
        if (failure == "read-error") Assert.Contains("HTTP status: 500", result.Output);
    }

    [Fact]
    public async Task WriteFailure_RerunSkipsAppliedMilestone()
    {
        var applied = new HashSet<int>();
        var fail = true;
        await using var server = await GitHubLoopbackServer.StartAsync(async (context, request) =>
        {
            string json;

            if (request.Method == "PATCH")
            {
                var number = int.Parse(request.Path.Split('/')[^1]);

                if (number == 3 && fail)
                {
                    fail = false;
                    context.Response.StatusCode = 500;
                }
                else applied.Add(number);

                json = "{}";
            }
            else if (request.Path.EndsWith("/milestones/7", StringComparison.Ordinal)) json = """{"state":"open"}""";
            else if (request.Path.EndsWith("/pulls/42", StringComparison.Ordinal))
            {
                json = JsonSerializer.Serialize(new
                {
                    number = 42, state = "open", @base = new { @ref = "main", sha = Sha },
                    milestone = applied.Contains(42) ? new { number = 7 } : null,
                    body = $"https://github.com/owner/repo/compare/v1...v2 ([aaaa](https://github.com/owner/repo/commit/{Sha}))"
                });
            }
            else if (request.Path.Contains("/compare/", StringComparison.Ordinal))
                json = JsonSerializer.Serialize(new { status = "ahead", commits = new[] { new { sha = Sha } } });
            else if (request.Path.EndsWith("/pulls", StringComparison.Ordinal))
                json = JsonSerializer.Serialize(new[]
                {
                    new
                    {
                        number = 3, merged_at = "2025-01-01T00:00:00Z", merge_commit_sha = Sha,
                        milestone = applied.Contains(3) ? new { number = 7 } : null, @base = new { @ref = "main" }
                    }
                });
            else json = """[{"filename":"src/LaraSharp/Runtime.cs"}]""";

            context.Response.ContentType = "application/json";
            await context.Response.WriteAsync(json);
        });
        var first = await tool.ExecuteAsync("{}", server.Address, TestContext.Current.CancellationToken,
            command: "release-sync", arguments: ["42", "7"]);
        Assert.NotEqual(0, first.ExitCode);
        var second = await tool.ExecuteAsync("{}", server.Address, TestContext.Current.CancellationToken,
            command: "release-sync", arguments: ["42", "7"]);
        Assert.True(second.ExitCode == 0, second.Output);
        Assert.Equal(new[] { "/repos/owner/repo/issues/42", "/repos/owner/repo/issues/3", "/repos/owner/repo/issues/3" },
            server.Requests.Where(request => request.Method == "PATCH").Select(request => request.Path));
        Assert.DoesNotContain("test-secret", first.Output);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task UnsafePagination_StopsWithoutWrites(bool foreign)
    {
        await using var other = await GitHubLoopbackServer.StartAsync((_, _) => Task.CompletedTask);
        await using var server = await GitHubLoopbackServer.StartAsync(async (context, request) =>
        {
            string json;

            if (request.Path.EndsWith("/milestones/7", StringComparison.Ordinal)) json = """{"state":"open"}""";
            else if (request.Path.EndsWith("/pulls/42", StringComparison.Ordinal))
            {
                json = JsonSerializer.Serialize(new
                {
                    number = 42, state = "open", @base = new { @ref = "main", sha = Sha },
                    body = $"https://github.com/owner/repo/compare/v1...v2 ([aaaa](https://github.com/owner/repo/commit/{Sha}))"
                });
            }
            else
            {
                var next = context.Request.Path + context.Request.QueryString;
                if (foreign) next = new Uri(other.Address, "stolen").ToString();
                context.Response.Headers.Link = $"<{next}>; rel=\"next\"";
                json = JsonSerializer.Serialize(new { status = "ahead", commits = new[] { new { sha = Sha } } });
            }

            context.Response.ContentType = "application/json";
            await context.Response.WriteAsync(json);
        });
        var result = await tool.ExecuteAsync("{}", server.Address, TestContext.Current.CancellationToken,
            command: "release-sync", arguments: ["42", "7"]);
        Assert.NotEqual(0, result.ExitCode);
        Assert.Empty(other.Requests);
        Assert.DoesNotContain(server.Requests, request => request.Method == "PATCH");
        Assert.DoesNotContain("test-secret", result.Output);
    }

    [Fact]
    public async Task PaginatedReads_DeduplicateAndReportUnmatchedAfterWrites()
    {
        var unmatched = new string('b', 40);
        await using var server = await GitHubLoopbackServer.StartAsync(async (context, request) =>
        {
            string json;
            var page = context.Request.Query.ContainsKey("page");

            if (request.Method == "PATCH") json = "{}";
            else if (request.Path.EndsWith("/milestones/7", StringComparison.Ordinal)) json = """{"state":"open"}""";
            else if (request.Path.EndsWith("/pulls/42", StringComparison.Ordinal))
            {
                var note = $"([aaaa](https://github.com/owner/repo/commit/{Sha}))";
                var body = $"https://github.com/owner/repo/compare/v1...v2 {note} {note} ([bbbb](https://github.com/owner/repo/commit/{unmatched}))";
                json = JsonSerializer.Serialize(new { number = 42, state = "open", @base = new { @ref = "main", sha = Sha }, body });
            }
            else if (request.Path.Contains("/compare/", StringComparison.Ordinal))
            {
                if (!page) context.Response.Headers.Link = $"<{context.Request.Scheme}://{context.Request.Host}{context.Request.Path}?page=2>; rel=\"next\"";
                var sha = page ? unmatched : Sha;
                json = JsonSerializer.Serialize(new { status = "ahead", commits = new[] { new { sha } }, files = Array.Empty<object>() });
            }
            else if (request.Path.Contains(unmatched, StringComparison.Ordinal)) json = "[]";
            else if (request.Path.EndsWith("/pulls", StringComparison.Ordinal))
            {
                if (!page)
                {
                    context.Response.Headers.Link = $"<{context.Request.Scheme}://{context.Request.Host}{context.Request.Path}?page=2>; rel=\"next\"";
                    json = "[]";
                }
                else
                    json = JsonSerializer.Serialize(new[]
                    {
                        new
                        {
                            number = 3, merged_at = "2025-01-01T00:00:00Z",
                            merge_commit_sha = Sha, @base = new { @ref = "main" }
                        }
                    });
            }
            else if (!page)
            {
                context.Response.Headers.Link = $"<{context.Request.Scheme}://{context.Request.Host}{context.Request.Path}?page=2>; rel=\"next\"";
                json = "[]";
            }
            else json = """[{"filename":"src/LaraSharp/Runtime.cs"}]""";

            context.Response.ContentType = "application/json";
            await context.Response.WriteAsync(json);
        });
        var result = await tool.ExecuteAsync("{}", server.Address, TestContext.Current.CancellationToken,
            command: "release-sync", arguments: ["42", "7"]);
        Assert.NotEqual(0, result.ExitCode);
        Assert.Contains(unmatched, result.Output);
        Assert.Equal(new[] { "/repos/owner/repo/issues/42", "/repos/owner/repo/issues/3" },
            server.Requests.Where(request => request.Method == "PATCH").Select(request => request.Path));
        Assert.Equal(2, server.Requests.Count(request => request.Path.Contains($"/commits/{Sha}/pulls", StringComparison.Ordinal)));
        Assert.Equal(2, server.Requests.Count(request => request.Path.EndsWith("/pulls/3/files", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task MultipleRuntimePulls_ReplaceMilestonesInNumericOrderAfterRelease()
    {
        await using var server = await GitHubLoopbackServer.StartAsync(async (context, request) =>
        {
            string json;

            if (request.Method == "PATCH") json = "{}";
            else if (request.Path.EndsWith("/milestones/7", StringComparison.Ordinal)) json = """{"state":"open"}""";
            else if (request.Path.EndsWith("/pulls/42", StringComparison.Ordinal))
            {
                json = JsonSerializer.Serialize(new
                {
                    number = 42, state = "open", @base = new { @ref = "main", sha = Sha },
                    milestone = new { number = 8 },
                    body = $"https://github.com/owner/repo/compare/v1...v2 ([aaaa](https://github.com/owner/repo/commit/{Sha}))"
                });
            }
            else if (request.Path.Contains("/compare/", StringComparison.Ordinal))
                json = JsonSerializer.Serialize(new { status = "ahead", commits = new[] { new { sha = Sha } } });
            else if (request.Path.EndsWith("/pulls", StringComparison.Ordinal))
                json = JsonSerializer.Serialize(new[] { 12, 3, 9, 3 }.Select(number => new
                {
                    number, merged_at = "2025-01-01T00:00:00Z",
                    merge_commit_sha = Sha, @base = new { @ref = "main" }, milestone = new { number = number == 9 ? 7 : 8 }
                }));
            else json = """[{"filename":"src/LaraSharp/Runtime.cs"}]""";

            context.Response.ContentType = "application/json";
            await context.Response.WriteAsync(json);
        });
        var result = await tool.ExecuteAsync("{}", server.Address, TestContext.Current.CancellationToken,
            command: "release-sync", arguments: ["42", "7"]);
        Assert.True(result.ExitCode == 0, result.Output);
        var writes = server.Requests.Where(request => request.Method == "PATCH").ToArray();
        Assert.Equal(new[] { "/repos/owner/repo/issues/42", "/repos/owner/repo/issues/3", "/repos/owner/repo/issues/12" },
            writes.Select(request => request.Path));

        foreach (var write in writes)
        {
            using var body = JsonDocument.Parse(write.Body);
            Assert.Equal(7, body.RootElement.GetProperty("milestone").GetInt32());
        }
    }

    [Theory]
    [InlineData("milestone", "read milestone")]
    [InlineData("release", "read release pull request")]
    [InlineData("comparison", "compare release commits")]
    [InlineData("candidates", "read commit pull requests")]
    [InlineData("files", "read pull request files")]
    public async Task EachReadFailure_StopsBeforeWritesAndLogsOnce(string failure, string operation)
    {
        await using var server = await GitHubLoopbackServer.StartAsync(async (context, request) =>
        {
            var stage = "files";
            if (request.Path.EndsWith("/milestones/7", StringComparison.Ordinal)) stage = "milestone";
            else if (request.Path.EndsWith("/pulls/42", StringComparison.Ordinal)) stage = "release";
            else if (request.Path.Contains("/compare/", StringComparison.Ordinal)) stage = "comparison";
            else if (request.Path.EndsWith("/pulls", StringComparison.Ordinal)) stage = "candidates";
            string json;

            if (stage == failure)
            {
                context.Response.StatusCode = 500;
                json = """{"message":"test-secret"}""";
            }
            else if (stage == "milestone") json = """{"state":"open"}""";
            else if (stage == "release")
                json = JsonSerializer.Serialize(new
                {
                    number = 42, state = "open", @base = new { @ref = "main", sha = Sha },
                    body = $"https://github.com/owner/repo/compare/v1...v2 ([aaaa](https://github.com/owner/repo/commit/{Sha}))"
                });
            else if (stage == "comparison")
                json = JsonSerializer.Serialize(new { status = "ahead", commits = new[] { new { sha = Sha } } });
            else if (stage == "candidates")
                json = JsonSerializer.Serialize(new[]
                {
                    new
                    {
                        number = 3, merged_at = "2025-01-01T00:00:00Z", merge_commit_sha = Sha,
                        @base = new { @ref = "main" }
                    }
                });
            else json = """[{"filename":"src/LaraSharp/Runtime.cs"}]""";

            context.Response.ContentType = "application/json";
            await context.Response.WriteAsync(json);
        });
        var result = await tool.ExecuteAsync("{}", server.Address, TestContext.Current.CancellationToken,
            command: "release-sync", arguments: ["42", "7"]);
        Assert.NotEqual(0, result.ExitCode);
        Assert.DoesNotContain(server.Requests, request => request.Method == "PATCH");
        Assert.Equal(1, result.Output.Split(operation, StringSplitOptions.None).Length - 1);
        Assert.DoesNotContain("test-secret", result.Output);
    }
}