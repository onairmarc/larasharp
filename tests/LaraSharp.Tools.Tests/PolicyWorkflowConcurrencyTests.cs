using System.Text.RegularExpressions;
using Xunit;

namespace LaraSharp.Tools.Tests;

public sealed class PolicyWorkflowConcurrencyTests
{
    [Fact]
    public void PolicyWorkflows_ShareQueuedRepositoryWideConcurrencyGroup()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "LaraSharp.sln")))
        {
            root = root.Parent;
        }

        Assert.NotNull(root);
        var groups = new[] { "policy-issue.yml", "policy-pull-request.yml" }
            .Select(name => File.ReadAllText(Path.Combine(root.FullName, ".github", "workflows", name)))
            .Select(text => Regex.Match(text, @"(?m)^concurrency:\s*\r?\n    group: ([a-z0-9-]+)\r?\n    queue: max\s*$"))
            .ToArray();

        Assert.All(groups, match => Assert.True(match.Success));
        Assert.Equal(groups[0].Groups[1].Value, groups[1].Groups[1].Value);
    }
}
