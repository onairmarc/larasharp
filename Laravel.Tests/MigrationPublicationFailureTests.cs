using Laravel.Database;
using Laravel.Database.Internal;
using Laravel.ExamplePackage;
using Laravel.Foundation;
using Laravel.Tests.TestSupport;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Laravel.Tests;

public class MigrationPublicationFailureTests
{
    private const string PackageMigrationSource = """
                                                  using Laravel.Database;
                                                  namespace Example;
                                                  [MigrationVersion(20261211001)]
                                                  public sealed class PackagePublishedItems : Migration
                                                  {
                                                      public override void Up(MigrationOperations operations) { }
                                                      public override void Down(MigrationOperations operations) { }
                                                  }
                                                  """;
    [Theory]
    [InlineData(MigrationOutputFailure.Write)]
    [InlineData(MigrationOutputFailure.Flush)]
    [InlineData(MigrationOutputFailure.Dispose)]
    [InlineData(MigrationOutputFailure.WriteAndDispose)]
    public async Task Publish_OutputFailure_PreservesFileAndReportsCreatedPaths(MigrationOutputFailure failure)
    {
        var project = Path.Combine(Path.GetTempPath(), $"laravel-publish-{Guid.NewGuid():N}");
        Directory.CreateDirectory(project);
        await File.WriteAllTextAsync(Path.Combine(project, "Example.csproj"), "<Project />", TestContext.Current.CancellationToken);
        try
        {
            var services = new ServiceCollection();
            services.AddPackageMigrations("example-package", typeof(PackagePublishedItems));
            services.AddPackageMigrationSources("example-package",
                new MigrationSource(20261211001, typeof(ExamplePackageServiceProvider).Assembly,
                    "PackagePublishedItems", PackageMigrationSource));
            var operationError = new IOException("operation failed");
            var disposeError = new IOException("disposal failed");
            var directory = Path.Combine(project, "Database", "Migrations");
            var output = Path.Combine(directory, "20261210083001_PackagePublishedItems.cs");

            var error = await Assert.ThrowsAsync<InvalidOperationException>(() => MigrationPublisher.PublishAsync(services, "example-package", project,
                path => new FaultingMigrationOutputStream(new FileStream(path, FileMode.CreateNew), failure, operationError, disposeError),
                new DateTime(2026, 12, 10, 8, 30, 0, DateTimeKind.Utc)));

            Assert.Contains(Path.Combine(project, "Database", "Migrations"), error.Message);
            Assert.Contains(directory, error.Message);
            Assert.Contains(output, error.Message);
            Assert.True(File.Exists(output));
            if (failure == MigrationOutputFailure.WriteAndDispose)
            {
                var combined = Assert.IsType<AggregateException>(error.InnerException);
                Assert.Equal([operationError, disposeError], combined.InnerExceptions);
            }
            else
                Assert.Same(failure == MigrationOutputFailure.Dispose ? disposeError : operationError, error.InnerException);
        }
        finally
        {
            Directory.Delete(project, true);
        }
    }

    [Fact]
    public async Task Publish_SymlinkedMigrationsDirectory_RejectsBeforeWriting()
    {
        var root = Path.Combine(Path.GetTempPath(), $"laravel-publish-{Guid.NewGuid():N}");
        var project = Path.Combine(root, "project");
        var outside = Path.Combine(root, "outside");
        Directory.CreateDirectory(project);
        Directory.CreateDirectory(outside);
        await File.WriteAllTextAsync(Path.Combine(project, "Example.csproj"), "<Project />", TestContext.Current.CancellationToken);
        try
        {
            try
            {
                Directory.CreateSymbolicLink(Path.Combine(project, "Database"), outside);
            }
            catch (Exception linkError) when (linkError is IOException or UnauthorizedAccessException or PlatformNotSupportedException)
            {
                Assert.Skip("Symbolic links are not available on this system.");
                return;
            }

            var services = new ServiceCollection();
            services.AddPackageMigrations("example-package", typeof(PackagePublishedItems));
            services.AddPackageMigrationSources("example-package",
                new MigrationSource(20261211001, typeof(ExamplePackageServiceProvider).Assembly,
                    "PackagePublishedItems", PackageMigrationSource));

            var error = await Assert.ThrowsAsync<InvalidOperationException>(() => MigrationPublisher.PublishAsync(
                services, "example-package", project, path => new FileStream(path, FileMode.CreateNew),
                new DateTime(2026, 12, 10, 8, 30, 0, DateTimeKind.Utc)));

            Assert.Contains("symbolic links", error.Message);
            Assert.Empty(Directory.GetFileSystemEntries(outside));
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }

    [Fact]
    public async Task Publish_CreateNewRace_DoesNotOverwriteOrDeleteOtherFile()
    {
        var project = Path.Combine(Path.GetTempPath(), $"laravel-publish-{Guid.NewGuid():N}");
        Directory.CreateDirectory(project);
        await File.WriteAllTextAsync(Path.Combine(project, "Example.csproj"), "<Project />", TestContext.Current.CancellationToken);
        try
        {
            var services = new ServiceCollection();
            services.AddPackageMigrations("example-package", typeof(PackagePublishedItems));
            services.AddPackageMigrationSources("example-package",
                new MigrationSource(20261211001, typeof(ExamplePackageServiceProvider).Assembly,
                    "PackagePublishedItems", PackageMigrationSource));
            var output = Path.Combine(project, "Database", "Migrations", "20261210083001_PackagePublishedItems.cs");

            var error = await Assert.ThrowsAsync<InvalidOperationException>(() => MigrationPublisher.PublishAsync(services, "example-package", project, path =>
            {
                File.WriteAllText(path, "other process");
                return new FileStream(path, FileMode.CreateNew);
            }, new DateTime(2026, 12, 10, 8, 30, 0, DateTimeKind.Utc)));

            Assert.IsType<IOException>(error.InnerException);
            Assert.Contains(Path.GetDirectoryName(output)!, error.Message);
            Assert.DoesNotContain(output, error.Message);
            Assert.Equal("other process", await File.ReadAllTextAsync(output, TestContext.Current.CancellationToken));
        }
        finally
        {
            Directory.Delete(project, true);
        }
    }

    [Fact]
    public async Task Publish_SecondWriteFails_ReportsAndPreservesBothFiles()
    {
        var project = Path.Combine(Path.GetTempPath(), $"laravel-publish-{Guid.NewGuid():N}");
        Directory.CreateDirectory(project);
        await File.WriteAllTextAsync(Path.Combine(project, "Example.csproj"), "<Project />", TestContext.Current.CancellationToken);
        try
        {
            var services = new ServiceCollection();
            var assembly = new MultipleMigrationResourceAssembly();
            services.AddPackageMigrations("example-package", typeof(PackagePublishedItems), typeof(PackagePublishedOther));
            services.AddPackageMigrationSources("example-package",
                new MigrationSource(20261211001, assembly, "first.cs.txt"),
                new MigrationSource(20261211003, assembly, "second.cs.txt"));
            var directory = Path.Combine(project, "Database", "Migrations");
            var first = Path.Combine(directory, "20261211001_PackagePublishedItems.cs");
            var second = Path.Combine(directory, "20261211003_PackagePublishedOther.cs");
            var error = new IOException("second write failed");

            var result = await Assert.ThrowsAsync<InvalidOperationException>(() => MigrationPublisher.PublishAsync(
                services, "example-package", project, path => path == first
                    ? new FileStream(path, FileMode.CreateNew)
                    : new FaultingMigrationOutputStream(new FileStream(path, FileMode.CreateNew),
                        MigrationOutputFailure.Write, error, new IOException("unused"))));

            Assert.Same(error, result.InnerException);
            Assert.Contains(first, result.Message);
            Assert.Contains(second, result.Message);
            Assert.Equal("first source", await File.ReadAllTextAsync(first, TestContext.Current.CancellationToken));
            Assert.True(File.Exists(second));
        }
        finally
        {
            Directory.Delete(project, true);
        }
    }

    [Fact]
    public async Task PublishCommand_WriteAndDisposeFailures_ReturnsFailureAndPreservesOutput()
    {
        var project = Path.Combine(Path.GetTempPath(), $"laravel-publish-{Guid.NewGuid():N}");
        Directory.CreateDirectory(project);
        await File.WriteAllTextAsync(Path.Combine(project, "Example.csproj"), "<Project />", TestContext.Current.CancellationToken);
        try
        {
            var writeError = new IOException("private-write-error");
            var disposeError = new IOException("dispose failed");
            using var outputError = new StringWriter();
            var command = new CommandDispatcher(new ApplicationOptions(
                ["migrate:publish", "--package", "example-package", "--project", project]), builder =>
            {
                builder.NativeBuilder.Services.AddPackageMigrations("example-package", typeof(PackagePublishedItems));
                builder.NativeBuilder.Services.AddPackageMigrationSources("example-package",
                    new MigrationSource(20261211001, typeof(ExamplePackageServiceProvider).Assembly,
                        "PackagePublishedItems", PackageMigrationSource));
            }, path => new FaultingMigrationOutputStream(new FileStream(path, FileMode.CreateNew),
                MigrationOutputFailure.WriteAndDispose, writeError, disposeError), outputError);

            Assert.NotEqual(0, await command.RunAsync());
            var failure = Assert.IsType<InvalidOperationException>(command.Error);
            var combined = Assert.IsType<AggregateException>(failure.InnerException);
            Assert.Equal([writeError, disposeError], combined.InnerExceptions);
            var output = Directory.GetFiles(Path.Combine(project, "Database", "Migrations"), "*_PackagePublishedItems.cs").Single();
            Assert.Contains(output, failure.Message);
            Assert.True(File.Exists(output));
            Assert.Equal(1, new FileInfo(output).Length);
            Assert.Contains("publication failed: InvalidOperationException", outputError.ToString());
            Assert.Contains("inspect the reported paths for incomplete files before retrying", outputError.ToString());
            Assert.DoesNotContain("private-write-error", outputError.ToString());
        }
        finally
        {
            Directory.Delete(project, true);
        }
    }
}