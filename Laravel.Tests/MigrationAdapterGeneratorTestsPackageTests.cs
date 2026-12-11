using System.Diagnostics;
using System.IO.Compression;
using Laravel.Generators;
using Microsoft.AspNetCore.Http;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Laravel.Tests;

public class MigrationAdapterGeneratorTestsPackageTests
{
    [Fact]
    public async Task Package_ConsumerBuild_UsesRegistryWithoutRegeneratingMigrationAdapters()
    {
        var root = FindRepositoryRoot();
        var project = Path.Combine(root, "Laravel", "Laravel.csproj");
        var configuration = new DirectoryInfo(AppContext.BaseDirectory).Parent!.Name;
        var directory = Path.Combine(Path.GetTempPath(), "laravel-package-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);

        try
        {
            await RunDotnet(root, "pack", project, "-c", configuration, "--no-build", "--output", directory);
            var packagePath = Assert.Single(Directory.GetFiles(directory, "*.nupkg"));
            using var package = ZipFile.OpenRead(packagePath);
            var analyzer = Assert.Single(package.Entries, entry => entry.FullName == "analyzers/dotnet/cs/Laravel.Generators.dll");
            using var analyzerBytes = new MemoryStream();
            using (var stream = analyzer.Open())
                await stream.CopyToAsync(analyzerBytes, TestContext.Current.CancellationToken);
            Assert.Equal(await File.ReadAllBytesAsync(typeof(MigrationAdapterGenerator).Assembly.Location, TestContext.Current.CancellationToken),
                analyzerBytes.ToArray());

            var library = Assert.Single(package.Entries, entry => entry.FullName.StartsWith("lib/", StringComparison.Ordinal) &&
                entry.FullName.EndsWith("/Laravel.dll", StringComparison.Ordinal));
            using var libraryBytes = new MemoryStream();
            using (var stream = library.Open())
                await stream.CopyToAsync(libraryBytes, TestContext.Current.CancellationToken);
            var paths = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator);
            var references = paths.Where(path => !Path.GetFileName(path).Equals("Laravel.dll", StringComparison.OrdinalIgnoreCase))
                .Select(path => MetadataReference.CreateFromFile(path)).Cast<MetadataReference>().ToList();
            references.Add(MetadataReference.CreateFromImage(libraryBytes.ToArray()));
            references.Add(MetadataReference.CreateFromFile(typeof(IMiddleware).Assembly.Location));
            references.Add(MetadataReference.CreateFromFile(typeof(IServiceCollection).Assembly.Location));
            var compilation = CSharpCompilation.Create("Consumer",
                [CSharpSyntaxTree.ParseText("public class Consumer {}", cancellationToken: TestContext.Current.CancellationToken)], references,
                new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
            GeneratorDriver driver = CSharpGeneratorDriver.Create(
                new ServiceRegistryGenerator().AsSourceGenerator(), new MigrationAdapterGenerator().AsSourceGenerator());
            driver = driver.RunGeneratorsAndUpdateCompilation(compilation, out var output, out var diagnostics, TestContext.Current.CancellationToken);
            var sources = driver.GetRunResult().Results.SelectMany(result => result.GeneratedSources).ToArray();

            Assert.Contains(sources, source => source.HintName == "Laravel.GeneratedServices.g.cs");
            Assert.DoesNotContain(sources, source => source.HintName == "Laravel.MigrationAdapters.g.cs");
            Assert.Empty(diagnostics.Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error));
            Assert.Empty(output.GetDiagnostics(TestContext.Current.CancellationToken).Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    private static string FindRepositoryRoot()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, "Laravel.sln")))
                return directory.FullName;
        }
        throw new DirectoryNotFoundException("Could not find Laravel.sln.");
    }

    private static async Task RunDotnet(string directory, params string[] arguments)
    {
        var start = new ProcessStartInfo("dotnet") { WorkingDirectory = directory, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var argument in arguments)
            start.ArgumentList.Add(argument);
        using var process = Process.Start(start) ?? throw new InvalidOperationException("Could not start dotnet.");
        var stdout = process.StandardOutput.ReadToEndAsync(TestContext.Current.CancellationToken);
        var stderr = process.StandardError.ReadToEndAsync(TestContext.Current.CancellationToken);
        await process.WaitForExitAsync(TestContext.Current.CancellationToken);
        Assert.True(process.ExitCode == 0, $"{await stdout}\n{await stderr}");
    }
}
