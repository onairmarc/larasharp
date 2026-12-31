using LaraSharp.Tests.TestSupport;
using Microsoft.CodeAnalysis;
using Xunit;

namespace LaraSharp.Tests;

public class ServiceRegistryGeneratorTests
{
    [Fact]
    public void Generator_EligibleTypes_CompilesDeterministically()
    {
        const string source = """
                              using Microsoft.AspNetCore.Http;
                              using System.Threading.Tasks;
                              interface IInherited : IMiddleware {}
                              internal partial class Both : IInherited
                              {
                                  public Task InvokeAsync(HttpContext context, RequestDelegate next) => next(context);
                              }
                              [LaraSharp.Http.Controller] internal partial class Both {}
                              internal class Outer
                              {
                                  [LaraSharp.Http.Controller] internal class Nested {}
                              }
                              [LaraSharp.Http.Controller] internal record RecordController;
                              abstract class Ignored : IMiddleware
                              {
                                  public abstract Task InvokeAsync(HttpContext context, RequestDelegate next);
                              }
                              namespace Other
                              {
                                  class ControllerAttribute : System.Attribute {}
                                  [Controller] class Unrelated {}
                              }
                              """;

        var first = ServiceRegistryCompilation.Generate(source);
        var second = ServiceRegistryCompilation.Generate(source);

        Assert.Empty(first.Diagnostics.Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error));
        Assert.Empty(first.Compilation.GetDiagnostics(TestContext.Current.CancellationToken).Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error));
        Assert.Equal(first.Text, second.Text);
        Assert.Contains("global::Both", first.Text);
        Assert.Contains("global::Outer.Nested", first.Text);
        Assert.Contains("global::RecordController", first.Text);
        Assert.DoesNotContain("Ignored", first.Text);
        Assert.DoesNotContain("Unrelated", first.Text);
        Assert.Equal(1, first.Text.Split("TryAddScoped<global::Both>").Length - 1);
    }

    [Fact]
    public void Generator_EmptyCompilation_EmitsCompilableRegistry()
    {
        var result = ServiceRegistryCompilation.Generate("");

        Assert.Contains("GeneratedServicesAttribute", result.Text);
        Assert.DoesNotContain("TryAddScoped", result.Text);
        Assert.Empty(result.Compilation.GetDiagnostics(TestContext.Current.CancellationToken).Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error));
    }

    [Theory]
    [InlineData("My.App", "LaraSharp.Generated_My_App")]
    [InlineData("Other-App", "LaraSharp.Generated_Other_App")]
    public void Generator_AssemblyName_IsolatesGeneratedRegistry(string assemblyName, string expectedNamespace)
    {
        const string source = "namespace LaraSharp { internal sealed class GeneratedServicesAttribute : System.Attribute {} }";

        var result = ServiceRegistryCompilation.Generate(source, assemblyName: assemblyName);

        Assert.Contains($"namespace {expectedNamespace}", result.Text);
        Assert.Empty(result.Compilation.GetDiagnostics(TestContext.Current.CancellationToken)
            .Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error));
    }

    [Fact]
    public void Generator_RouteMappingChanges_DoNotChangeRegistry()
    {
        const string types = "[LaraSharp.Http.Controller] internal class Z {} [LaraSharp.Http.Controller] internal class A {}";

        var first = ServiceRegistryCompilation.Generate(types);
        var second = ServiceRegistryCompilation.Generate(types + " class Routes { void Map() { System.Console.WriteLine(\"route\"); } }");

        Assert.Equal(first.Text, second.Text);
        Assert.True(first.Text.IndexOf("global::A", StringComparison.Ordinal) < first.Text.IndexOf("global::Z", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("[LaraSharp.Http.Controller] public class Generic<T> {}", "Generic", "generic")]
    [InlineData(
        "public abstract class Base : Microsoft.AspNetCore.Http.IMiddleware { public abstract System.Threading.Tasks.Task InvokeAsync(Microsoft.AspNetCore.Http.HttpContext c, Microsoft.AspNetCore.Http.RequestDelegate n); } public class Generic<T> : Base { public override System.Threading.Tasks.Task InvokeAsync(Microsoft.AspNetCore.Http.HttpContext c, Microsoft.AspNetCore.Http.RequestDelegate n) => n(c); }",
        "Generic", "generic")]
    [InlineData("public class Outer { [LaraSharp.Http.Controller] private class Hidden {} }", "Hidden", "inaccessible")]
    [InlineData("[LaraSharp.Http.Controller] file class Hidden {}", "Hidden", "inaccessible")]
    [InlineData("public class Outer<T> { [LaraSharp.Http.Controller] public class Hidden {} }", "Hidden", "generic")]
    [InlineData("public class Outer { [LaraSharp.Http.Controller] protected class Hidden {} }", "Hidden", "inaccessible")]
    [InlineData("public class Outer { [LaraSharp.Http.Controller] private protected class Hidden {} }", "Hidden", "inaccessible")]
    public void Generator_UnsupportedType_ReportsError(string source, string name, string reason)
    {
        var result = ServiceRegistryCompilation.Generate(source);

        var error = Assert.Single(result.Diagnostics.Where(diagnostic => diagnostic.Id == "LARAVEL001"));

        Assert.Equal(DiagnosticSeverity.Error, error.Severity);
        Assert.Contains(name, error.GetMessage());
        Assert.Contains(reason, error.GetMessage());
        Assert.DoesNotContain(name, result.Text);
    }
}
