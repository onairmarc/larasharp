using System.Collections.Immutable;
using System.Reflection;
using Laravel.Generators;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Xunit;

namespace Laravel.Tests.TestSupport;

internal static class ServiceRegistryCompilation
{
    internal static (Compilation Compilation, ImmutableArray<Diagnostic> Diagnostics, string Text) Generate(string source, bool useGenerator = true)
    {
        var paths = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator);
        var references = paths.Select(path => MetadataReference.CreateFromFile(path)).ToList();
        references.Add(MetadataReference.CreateFromFile(typeof(ControllerAttribute).Assembly.Location));
        references.Add(MetadataReference.CreateFromFile(typeof(Microsoft.AspNetCore.Http.IMiddleware).Assembly.Location));
        references.Add(MetadataReference.CreateFromFile(typeof(Microsoft.Extensions.DependencyInjection.IServiceCollection).Assembly.Location));
        var compilation = CSharpCompilation.Create("Fixture", [CSharpSyntaxTree.ParseText(source)],
            references, new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        if (!useGenerator)
            return (compilation, [], "");
        GeneratorDriver driver = CSharpGeneratorDriver.Create(new ServiceRegistryGenerator().AsSourceGenerator());
        driver = driver.RunGeneratorsAndUpdateCompilation(compilation, out var output, out var diagnostics);
        return (output, diagnostics, driver.GetRunResult().Results.Single().GeneratedSources.Single().SourceText.ToString());
    }

    internal static Assembly LoadAssembly(string source, bool useGenerator)
    {
        var result = Generate(source, useGenerator);
        Assert.Empty(result.Diagnostics.Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error));
        using var stream = new MemoryStream();
        var emit = result.Compilation.Emit(stream, cancellationToken: TestContext.Current.CancellationToken);
        Assert.True(emit.Success, string.Join(Environment.NewLine, emit.Diagnostics));
        return Assembly.Load(stream.ToArray());
    }
}
