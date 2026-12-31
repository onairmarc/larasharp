using System.Collections.Immutable;
using LaraSharp.Analyzers;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using Xunit;

namespace LaraSharp.Tests;

public class LinqQuerySyntaxAnalyzerTests
{
    [Theory]
    [InlineData("from item in items where item > 0 select item", 1)]
    [InlineData("items.Where(item => item > 0)", 0)]
    [InlineData("from item in items select (from inner in items select inner)", 2)]
    public async Task Analyzer_DefaultSettings_ReportsQueryExpressions(string expression, int expected)
    {
        var source = $"class Example {{ object Query() => {expression}; }}";
        var tree = CSharpSyntaxTree.ParseText(source, cancellationToken: TestContext.Current.CancellationToken);
        var compilation = CSharpCompilation.Create("Fixture", [tree], options: new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));

        var diagnostics = await compilation.WithAnalyzers(ImmutableArray.Create<DiagnosticAnalyzer>(new LinqQuerySyntaxAnalyzer()))
            .GetAnalyzerDiagnosticsAsync(TestContext.Current.CancellationToken);

        Assert.Equal(expected, diagnostics.Length);
        Assert.All(diagnostics, diagnostic =>
        {
            Assert.Equal("LARAVEL003", diagnostic.Id);
            Assert.Equal(DiagnosticSeverity.Error, diagnostic.Severity);
            Assert.Equal("from", diagnostic.Location.SourceTree!.GetText(TestContext.Current.CancellationToken).ToString(diagnostic.Location.SourceSpan));
        });
    }

    [Fact]
    public async Task Analyzer_Disabled_DoesNotReport()
    {
        var tree = CSharpSyntaxTree.ParseText("class Example { object Query() => from item in items select item; }",
            cancellationToken: TestContext.Current.CancellationToken);
        var options = new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary)
            .WithSpecificDiagnosticOptions(ImmutableDictionary<string, ReportDiagnostic>.Empty.Add("LARAVEL003", ReportDiagnostic.Suppress));
        var compilation = CSharpCompilation.Create("Fixture", [tree], options: options);

        var diagnostics = await compilation.WithAnalyzers(ImmutableArray.Create<DiagnosticAnalyzer>(new LinqQuerySyntaxAnalyzer()))
            .GetAnalyzerDiagnosticsAsync(TestContext.Current.CancellationToken);

        Assert.Empty(diagnostics);
    }
}
