using System.Collections.Immutable;
using Laravel.Generators;
using Laravel.Tests.TestSupport;
using Microsoft.CodeAnalysis.Diagnostics;
using Xunit;

namespace Laravel.Tests;

public class MigrationDeclarationAnalyzerTests
{
    [Theory]
    [InlineData("[MigrationVersion(1, \"valid-id\")]", 0)]
    [InlineData("[MigrationVersion(1, \"INVALID\")]", 1)]
    [InlineData("[TimestampedMigration(2026, 12, 10, 8, 30, \"valid-id\")]", 0)]
    [InlineData("[TimestampedMigration(2026, 12, 10, 8, 30, \"Invalid\")]", 1)]
    [InlineData("[PublishedMigration(\"application\")][MigrationVersion(1, \"valid-id\")]", 1)]
    [InlineData("[PublishedMigration(\"Bad\")][MigrationVersion(1, \"valid-id\")]", 1)]
    [InlineData("[PublishedMigration(\"package\")]", 1)]
    public async Task Analyzer_InvalidIdentity_ReportsDiagnostic(string attributes, int expected)
    {
        var source = $$"""
                       using Laravel.Database;
                       {{attributes}}
                       class Example : Migration
                       {
                           public override void Up(MigrationOperations operations) { }
                           public override void Down(MigrationOperations operations) { }
                       }
                       """;
        var compilation = ServiceRegistryCompilation.Generate(source, false).Compilation;

        var diagnostics = await compilation.WithAnalyzers(ImmutableArray.Create<DiagnosticAnalyzer>(new MigrationDeclarationAnalyzer()))
            .GetAnalyzerDiagnosticsAsync(TestContext.Current.CancellationToken);

        Assert.Equal(expected, diagnostics.Count(diagnostic => diagnostic.Id == "LARAVEL003"));
    }

    [Fact]
    public async Task Analyzer_PartialsAndDuplicate_ReportsEachSymbolOnce()
    {
        const string source = """
                              using Laravel.Database;
                              [PublishedMigration("package")][MigrationVersion(1, "same")]
                              partial class First : Migration
                              {
                                  public override void Up(MigrationOperations operations) { }
                                  public override void Down(MigrationOperations operations) { }
                              }
                              partial class First { }
                              [PublishedMigration("package")][MigrationVersion(2, "same")]
                              class Second : Migration
                              {
                                  public override void Up(MigrationOperations operations) { }
                                  public override void Down(MigrationOperations operations) { }
                              }
                              """;
        var compilation = ServiceRegistryCompilation.Generate(source, false).Compilation;

        var diagnostics = await compilation.WithAnalyzers(ImmutableArray.Create<DiagnosticAnalyzer>(new MigrationDeclarationAnalyzer()))
            .GetAnalyzerDiagnosticsAsync(TestContext.Current.CancellationToken);

        Assert.Equal(2, diagnostics.Count(diagnostic => diagnostic.Id == "LARAVEL004"));
    }
}
