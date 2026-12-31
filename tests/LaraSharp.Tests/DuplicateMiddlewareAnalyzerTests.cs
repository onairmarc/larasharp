using System.Collections.Immutable;
using LaraSharp.Generators;
using LaraSharp.Tests.TestSupport;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Xunit;

namespace LaraSharp.Tests;

public class DuplicateMiddlewareAnalyzerTests
{
    [Theory]
    [InlineData("group.WithMiddleware<First>().WithMiddleware<Second>().WithMiddleware<First>()", 1)]
    [InlineData("group.WithMiddleware<First>().WithMiddleware<First>().WithMiddleware<First>()", 2)]
    [InlineData("group.WithMiddleware<First>().WithMiddleware<Second>()", 0)]
    [InlineData("group.WithMiddleware<Second>().ReplaceMiddleware<First, Second>()", 0)]
    [InlineData("group.ReplaceMiddleware<First, Second>().WithMiddleware<Second>()", 0)]
    [InlineData("group.ReplaceMiddleware<First, Second>().WithMiddleware<First>()", 0)]
    public async Task Analyzer_FluentRegistrations_ReportsDuplicates(string expression, int expected)
    {
        var source = $$"""
                       class First {}
                       class Second {}
                       class Routes
                       {
                           void Register(LaraSharp.Routing.PendingRouteGroup group)
                           {
                               {{expression}};
                           }
                       }
                       """;

        var compilation = ServiceRegistryCompilation.Generate(source, false).Compilation;
        var diagnostics = await compilation.WithAnalyzers(ImmutableArray.Create<DiagnosticAnalyzer>(new DuplicateMiddlewareAnalyzer()))
            .GetAnalyzerDiagnosticsAsync(TestContext.Current.CancellationToken);

        Assert.Equal(expected, diagnostics.Count(diagnostic => diagnostic.Id == "LARAVEL002"));
        Assert.All(diagnostics, diagnostic => Assert.Equal(DiagnosticSeverity.Warning, diagnostic.Severity));
    }

    [Fact]
    public async Task Analyzer_RouteRegistrations_ReportsDuplicate()
    {
        const string source = """
                              using LaraSharp.Routing;
                              class First {}
                              class Routes
                              {
                                  void Register(Microsoft.AspNetCore.Builder.RouteHandlerBuilder route)
                                  {
                                      route.WithMiddleware<First>().WithMiddleware<First>();
                                  }
                              }
                              """;

        var compilation = ServiceRegistryCompilation.Generate(source, false).Compilation;
        var diagnostics = await compilation.WithAnalyzers(ImmutableArray.Create<DiagnosticAnalyzer>(new DuplicateMiddlewareAnalyzer()))
            .GetAnalyzerDiagnosticsAsync(TestContext.Current.CancellationToken);

        Assert.Equal("LARAVEL002", Assert.Single(diagnostics).Id);
    }

    [Fact]
    public async Task Analyzer_SeparateRegistrationsOnLocal_ReportsDuplicate()
    {
        const string source = """
                              class First {}
                              class Second {}
                              class Routes
                              {
                                  void Register(LaraSharp.Application app)
                                  {
                                      var group = app.Routes.Prefix("/api");
                                      group.WithMiddleware<First>();
                                      group.WithMiddleware<Second>();
                                      group.WithMiddleware<First>();
                                  }
                              }
                              """;

        var compilation = ServiceRegistryCompilation.Generate(source, false).Compilation;
        var diagnostics = await compilation.WithAnalyzers(ImmutableArray.Create<DiagnosticAnalyzer>(new DuplicateMiddlewareAnalyzer()))
            .GetAnalyzerDiagnosticsAsync(TestContext.Current.CancellationToken);

        Assert.Equal("LARAVEL002", Assert.Single(diagnostics).Id);
    }

    [Fact]
    public async Task Analyzer_DifferentGroupsAndUnrelatedMethods_DoesNotWarn()
    {
        const string source = """
                              class First {}
                              class Other
                              {
                                  public Other WithMiddleware<T>() => this;
                              }
                              class Routes
                              {
                                  void Register(LaraSharp.Application app, Other other)
                                  {
                                      var first = app.Routes.Prefix("/api");
                                      var second = app.Routes.Prefix("/web");
                                      first.WithMiddleware<First>();
                                      second.WithMiddleware<First>();
                                      other.WithMiddleware<First>().WithMiddleware<First>();
                                  }
                              }
                              """;

        var compilation = ServiceRegistryCompilation.Generate(source, false).Compilation;
        var diagnostics = await compilation.WithAnalyzers(ImmutableArray.Create<DiagnosticAnalyzer>(new DuplicateMiddlewareAnalyzer()))
            .GetAnalyzerDiagnosticsAsync(TestContext.Current.CancellationToken);

        Assert.Empty(diagnostics);
    }
}