using Laravel.Database.Models;
using Laravel.Generators;
using Laravel.Tests.TestSupport;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using Xunit;

namespace Laravel.Tests;

public class ModelRegistryGeneratorTests
{
    [Fact]
    public void Generator_ValidModels_EmitsCompilableSortedRegistry()
    {
        const string source = """
                              using Laravel.Database.Models;
                              public sealed class Zebra : Model;
                              public partial class Apple : Model;
                              public partial class Apple;
                              public abstract class Base : Model;
                              """;
        var compilation = ServiceRegistryCompilation.Generate(source, false).Compilation;
        GeneratorDriver driver = CSharpGeneratorDriver.Create(new ModelRegistryGenerator().AsSourceGenerator());
        driver = driver.RunGeneratorsAndUpdateCompilation(compilation, out var output, out var diagnostics, TestContext.Current.CancellationToken);

        Assert.Empty(diagnostics.Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error));
        Assert.Empty(output.GetDiagnostics(TestContext.Current.CancellationToken).Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error));
        var generated = Assert.Single(driver.GetRunResult().Results.Single().GeneratedSources).SourceText.ToString();
        Assert.Contains("namespace Generated;", generated);
        Assert.True(generated.IndexOf("global::Apple", StringComparison.Ordinal) < generated.IndexOf("global::Zebra", StringComparison.Ordinal));
        Assert.Equal(1, generated.Split("typeof(global::Apple)", StringSplitOptions.None).Length - 1);
        Assert.DoesNotContain("typeof(global::Base)", generated);
    }

    [Fact]
    public void Generator_CustomRootNamespace_UsesRootInsteadOfAssemblyName()
    {
        var compilation = ServiceRegistryCompilation.Generate("public sealed class Widget : Laravel.Database.Models.Model;", false).Compilation;
        GeneratorDriver driver = CSharpGeneratorDriver.Create(
            [new ModelRegistryGenerator().AsSourceGenerator()],
            optionsProvider: new RootNamespaceOptionsProvider());
        driver = driver.RunGeneratorsAndUpdateCompilation(compilation, out var output, out var diagnostics, TestContext.Current.CancellationToken);

        Assert.Empty(diagnostics.Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error));
        Assert.Empty(output.GetDiagnostics(TestContext.Current.CancellationToken).Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error));
        var generated = Assert.Single(driver.GetRunResult().Results.Single().GeneratedSources).SourceText.ToString();
        Assert.Contains("namespace Custom.Product.Generated;", generated);
    }

    [Theory]
    [InlineData("public sealed class Invalid<T> : Model;")]
    [InlineData("public class Container { private sealed class Invalid : Model; }")]
    public void Generator_UnsupportedModel_ReportsError(string declaration)
    {
        var compilation = ServiceRegistryCompilation.Generate("using Laravel.Database.Models; " + declaration, false).Compilation;
        GeneratorDriver driver = CSharpGeneratorDriver.Create(new ModelRegistryGenerator().AsSourceGenerator());
        driver = driver.RunGenerators(compilation, TestContext.Current.CancellationToken);
        Assert.Contains(driver.GetRunResult().Diagnostics, diagnostic => diagnostic.Id == "LARAVEL020" && diagnostic.Severity == DiagnosticSeverity.Error);
    }

    [Fact]
    public void Generator_ValidModels_RegistryExposesModelTypes()
    {
        const string source = "public sealed class Widget : Laravel.Database.Models.Model;";
        var compilation = ServiceRegistryCompilation.Generate(source, false).Compilation;
        GeneratorDriver driver = CSharpGeneratorDriver.Create(new ModelRegistryGenerator().AsSourceGenerator());
        driver.RunGeneratorsAndUpdateCompilation(compilation, out var output, out var diagnostics, TestContext.Current.CancellationToken);

        Assert.Empty(diagnostics.Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error));
        using var stream = new MemoryStream();
        var emit = output.Emit(stream, cancellationToken: TestContext.Current.CancellationToken);
        Assert.True(emit.Success, string.Join(Environment.NewLine, emit.Diagnostics));
        var assembly = System.Reflection.Assembly.Load(stream.ToArray());
        var registry = assembly.GetType("Generated.Models", throwOnError: true)!;
        var method = typeof(ModelRegistryGeneratorTests).GetMethod(nameof(GetModels), System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!;
        var types = (IReadOnlyList<Type>)method.MakeGenericMethod(registry).Invoke(null, null)!;
        Assert.Contains(assembly.GetType("Widget", throwOnError: true)!, types);
    }

    private static IReadOnlyList<Type> GetModels<TRegistry>() where TRegistry : IGeneratedModelRegistry => TRegistry.Models;

    private sealed class RootNamespaceOptionsProvider : AnalyzerConfigOptionsProvider
    {
        public override AnalyzerConfigOptions GlobalOptions { get; } = new RootNamespaceOptions();
        public override AnalyzerConfigOptions GetOptions(SyntaxTree tree) => GlobalOptions;
        public override AnalyzerConfigOptions GetOptions(AdditionalText textFile) => GlobalOptions;
    }

    private sealed class RootNamespaceOptions : AnalyzerConfigOptions
    {
        public override bool TryGetValue(string key, out string value)
        {
            value = key == "build_property.RootNamespace" ? "Custom.Product" : null!;
            return value is not null;
        }
    }
}
