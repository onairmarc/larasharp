using System.Reflection;
using LaraSharp.Database.Models;
using LaraSharp.Generators;
using LaraSharp.Tests.TestSupport;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using Xunit;

namespace LaraSharp.Tests;

public class ModelRegistryGeneratorTests
{
    [Fact]
    public void Generator_ValidModels_EmitsCompilableSortedRegistry()
    {
        const string source = """
                              using LaraSharp.Database.Models;
                              public sealed class Zebra : Model;
                              public partial class Apple : Model;
                              public partial class Apple;
                              public abstract class Base : Model;
                              internal class Outer { internal sealed class Nested : Model; }
                              """;
        var compilation = ServiceRegistryCompilation.Generate(source, false).Compilation;
        GeneratorDriver driver = CSharpGeneratorDriver.Create(new ModelRegistryGenerator().AsSourceGenerator());
        driver = driver.RunGeneratorsAndUpdateCompilation(compilation, out var output, out var diagnostics, TestContext.Current.CancellationToken);

        Assert.Empty(diagnostics.Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error));
        Assert.Empty(output.GetDiagnostics(TestContext.Current.CancellationToken).Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error));
        var generated = Assert.Single(driver.GetRunResult().Results.Single().GeneratedSources).SourceText.ToString();
        Assert.Contains("namespace Generated;", generated);
        Assert.Contains("global::Outer.Nested", generated);
        Assert.True(generated.IndexOf("global::Apple", StringComparison.Ordinal) < generated.IndexOf("global::Zebra", StringComparison.Ordinal));
        Assert.Equal(1, generated.Split("typeof(global::Apple)").Length - 1);
        Assert.DoesNotContain("typeof(global::Base)", generated);
    }

    [Theory]
    [InlineData("Custom.Product", "Custom.Product")]
    [InlineData("class.namespace", "@class.@namespace")]
    [InlineData("Custom.class.Product", "Custom.@class.Product")]
    [InlineData("@class.Product", "@class.Product")]
    [InlineData("record.Generated", "record.Generated")]
    public void Generator_CustomRootNamespace_UsesRootInsteadOfAssemblyName(string rootNamespace, string expectedNamespace)
    {
        var compilation = ServiceRegistryCompilation.Generate("public sealed class Widget : LaraSharp.Database.Models.Model;", false).Compilation;
        GeneratorDriver driver = CSharpGeneratorDriver.Create(
            [new ModelRegistryGenerator().AsSourceGenerator()],
            optionsProvider: new RootNamespaceOptionsProvider(rootNamespace));
        driver = driver.RunGeneratorsAndUpdateCompilation(compilation, out var output, out var diagnostics, TestContext.Current.CancellationToken);

        Assert.Empty(diagnostics.Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error));
        Assert.Empty(output.GetDiagnostics(TestContext.Current.CancellationToken).Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error));
        var generated = Assert.Single(driver.GetRunResult().Results.Single().GeneratedSources).SourceText.ToString();
        Assert.Contains($"namespace {expectedNamespace}.Generated;", generated);
    }

    [Theory]
    [InlineData("Custom..Product")]
    [InlineData("123.Invalid")]
    [InlineData("Custom.Product;")]
    public void Generator_InvalidRootNamespace_ReportsError(string rootNamespace)
    {
        var compilation = ServiceRegistryCompilation.Generate("public sealed class Widget : LaraSharp.Database.Models.Model;", false).Compilation;
        GeneratorDriver driver = CSharpGeneratorDriver.Create(
            [new ModelRegistryGenerator().AsSourceGenerator()],
            optionsProvider: new RootNamespaceOptionsProvider(rootNamespace));
        driver = driver.RunGenerators(compilation, TestContext.Current.CancellationToken);

        Assert.Contains(driver.GetRunResult().Diagnostics, diagnostic => diagnostic.Id == "LARAVEL021" && diagnostic.Severity == DiagnosticSeverity.Error);
        Assert.Empty(driver.GetRunResult().Results.Single().GeneratedSources);
    }

    [Theory]
    [InlineData("public sealed class Invalid<T> : Model;", "generic")]
    [InlineData("public class Container { private sealed class Invalid : Model; }", "inaccessible")]
    [InlineData("file sealed class Invalid : Model;", "inaccessible")]
    [InlineData("public class Container<T> { public sealed class Invalid : Model; }", "generic")]
    [InlineData("public class Container { protected sealed class Invalid : Model; }", "inaccessible")]
    [InlineData("public class Container { private protected sealed class Invalid : Model; }", "inaccessible")]
    public void Generator_UnsupportedModel_ReportsError(string declaration, string reason)
    {
        var compilation = ServiceRegistryCompilation.Generate("using LaraSharp.Database.Models; " + declaration, false).Compilation;
        GeneratorDriver driver = CSharpGeneratorDriver.Create(new ModelRegistryGenerator().AsSourceGenerator());
        driver = driver.RunGenerators(compilation, TestContext.Current.CancellationToken);
        var error = Assert.Single(driver.GetRunResult().Diagnostics.Where(diagnostic => diagnostic.Id == "LARAVEL020"));
        Assert.Equal(DiagnosticSeverity.Error, error.Severity);
        Assert.Contains(reason, error.GetMessage());
        Assert.DoesNotContain("Invalid", driver.GetRunResult().Results.Single().GeneratedSources.Single().SourceText.ToString());
    }

    [Fact]
    public void Generator_ValidModels_RegistryExposesModelTypes()
    {
        const string source = "public sealed class Widget : LaraSharp.Database.Models.Model;";
        var compilation = ServiceRegistryCompilation.Generate(source, false).Compilation;
        GeneratorDriver driver = CSharpGeneratorDriver.Create(new ModelRegistryGenerator().AsSourceGenerator());
        driver.RunGeneratorsAndUpdateCompilation(compilation, out var output, out var diagnostics, TestContext.Current.CancellationToken);

        Assert.Empty(diagnostics.Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error));
        using var stream = new MemoryStream();
        var emit = output.Emit(stream, cancellationToken: TestContext.Current.CancellationToken);
        Assert.True(emit.Success, string.Join(Environment.NewLine, emit.Diagnostics));
        var assembly = Assembly.Load(stream.ToArray());
        var registry = assembly.GetType("Generated.Models", true)!;
        var method = typeof(ModelRegistryGeneratorTests).GetMethod(nameof(GetModels), BindingFlags.NonPublic | BindingFlags.Static)!;
        var types = (IReadOnlyList<Type>)method.MakeGenericMethod(registry).Invoke(null, null)!;
        Assert.Contains(assembly.GetType("Widget", true)!, types);
    }

    private static IReadOnlyList<Type> GetModels<TRegistry>() where TRegistry : IGeneratedModelRegistry
        => TRegistry.Models;

    private sealed class RootNamespaceOptionsProvider(string rootNamespace) : AnalyzerConfigOptionsProvider
    {
        public override AnalyzerConfigOptions GlobalOptions { get; } = new RootNamespaceOptions(rootNamespace);
        public override AnalyzerConfigOptions GetOptions(SyntaxTree tree)
            => GlobalOptions;
        public override AnalyzerConfigOptions GetOptions(AdditionalText textFile)
            => GlobalOptions;
    }

    private sealed class RootNamespaceOptions(string rootNamespace) : AnalyzerConfigOptions
    {
        public override bool TryGetValue(string key, out string value)
        {
            value = key == "build_property.RootNamespace" ? rootNamespace : null!;

            return value is not null;
        }
    }
}
