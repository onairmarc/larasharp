using Laravel.ExamplePackage;
using Laravel.ExamplePackage.Database.Migrations;
using Laravel.Database;
using Laravel.Database.Internal;
using Laravel.Foundation;
using Laravel.Tests.TestSupport;
using Microsoft.CodeAnalysis;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Laravel.Tests;

[Collection("Console error")]
public class PublishMigrationCommandTests
{
    private const string PackageMigrationSource = """
        using Laravel.Database;
        namespace Example;
        [MigrationVersion(20261211002)]
        public sealed class CreatePackageWidgets : Migration
        {
            public override void Up(MigrationOperations operations) { }
            public override void Down(MigrationOperations operations) { }
        }
        """;

    [Fact]
    public async Task Publish_Options_ReachPublicationHost()
    {
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var project = directory.FullName;
            var webRoot = Path.Combine(project, "wwwroot");
            Directory.CreateDirectory(webRoot);
            await File.WriteAllTextAsync(Path.Combine(project, "Example.csproj"), "<Project />", TestContext.Current.CancellationToken);
            var options = new ApplicationOptions(
                ["migrate:publish", "--package", "laravel.examplepackage", "--project", project, "--", "Example=command"])
            {
                ApplicationName = typeof(PublishMigrationCommandTests).Assembly.GetName().Name,
                EnvironmentName = "OptionsEnvironment",
                ContentRootPath = project,
                WebRootPath = webRoot,
            };
            var configured = false;
            var result = await Application.RunAsync(options, builder =>
            {
                configured = true;
                Assert.Equal(options.ApplicationName, builder.NativeBuilder.Environment.ApplicationName);
                Assert.Equal(options.EnvironmentName, builder.NativeBuilder.Environment.EnvironmentName);
                Assert.Equal(project, builder.NativeBuilder.Environment.ContentRootPath);
                Assert.Equal(webRoot, builder.NativeBuilder.Environment.WebRootPath);
                Assert.Equal("command", builder.NativeBuilder.Configuration["Example"]);
                Assert.Null(builder.NativeBuilder.Configuration["package"]);
                Assert.Null(builder.NativeBuilder.Configuration["project"]);
                builder.WithProvider<ExamplePackageServiceProvider>();
            });
            Assert.True(configured);
            Assert.Equal(0, result);
            Assert.Single(Directory.GetFiles(Path.Combine(project, "Database", "Migrations"), "*_CreatePackageWidgets.cs"));
        }
        finally
        {
            directory.Delete(true);
        }
    }

    [Fact]
    public async Task Publish_RegisteredPackage_CopiesResourceAndSkipsExistingFile()
    {
        var project = Path.Combine(Path.GetTempPath(), $"laravel-publish-{Guid.NewGuid():N}");
        Directory.CreateDirectory(project);
        await File.WriteAllTextAsync(Path.Combine(project, "Example.csproj"),
            "<Project><PropertyGroup><RootNamespace>ExampleApp</RootNamespace></PropertyGroup></Project>", TestContext.Current.CancellationToken);
        try
        {
            var args = new[] { "migrate:publish", "--package", "laravel.examplepackage", "--project", project };
            var command = PublishCommand.Create(args, builder => builder.WithProvider<ExamplePackageServiceProvider>());

            var result = await command.RunAsync();
            Assert.True(result == 0, command.Error?.ToString());
            var directory = Path.Combine(project, "Database", "Migrations");
            var output = Directory.GetFiles(directory, "*_CreatePackageWidgets.cs").Single();
            var source = await File.ReadAllTextAsync(output, TestContext.Current.CancellationToken);
            Assert.Contains("[PublishedMigration<Laravel.ExamplePackage.Database.Migrations.CreatePackageWidgets>]", source);
            Assert.Contains("namespace ExampleApp.Database.Migrations;", source);
            Assert.Contains("class CreatePackageWidgets", source);
            Assert.DoesNotContain("20261211002", source);
            var compilation = ServiceRegistryCompilation.Generate(source).Compilation;
            Assert.Empty(compilation.GetDiagnostics(TestContext.Current.CancellationToken).Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error));

            Assert.Equal(0, await PublishCommand.Create(args, builder => builder.WithProvider<ExamplePackageServiceProvider>()).RunAsync());
            Assert.Equal(source, await File.ReadAllTextAsync(output, TestContext.Current.CancellationToken));
            Assert.Single(Directory.GetFiles(directory, "*.cs"));
        }
        finally
        {
            Directory.Delete(project, true);
        }
    }

    [Theory]
    [InlineData("migrate:publish", "--help")]
    [InlineData("migrate:publish", "--unknown")]
    public async Task Publish_HelpOrUnknownOption_DoesNotConfigure(string command, string option)
    {
        var configured = false;

        var result = await PublishCommand.Create([command, option], _ => configured = true).RunAsync();

        Assert.Equal(option == "--help", result == 0);
        Assert.False(configured);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public async Task Publish_InvalidOptions_DoesNotConfigure(int scenario)
    {
        var configured = false;
        string[] arguments = scenario switch
        {
            0 => ["migrate:publish", "--project", "project"],
            1 => ["migrate:publish", "--package", "package"],
            2 => ["migrate:publish", "--package", "", "--project", "project"],
            3 => ["migrate:publish", "--package", "package", "--package", "other", "--project", "project"],
            _ => ["migrate:publish", "--package", "package", "--project", "project", "--project", "other"]
        };

        var result = await PublishCommand.Create(arguments, _ => configured = true).RunAsync();

        Assert.NotEqual(0, result);
        Assert.False(configured);
    }

    [Theory]
    [InlineData(".")]
    [InlineData("..")]
    [InlineData("con")]
    [InlineData("com1.txt")]
    [InlineData("name.")]
    [InlineData("../escape")]
    public async Task Publish_InvalidPackagePath_CreatesNoOutput(string packageId)
    {
        var project = Path.Combine(Path.GetTempPath(), $"laravel-publish-{Guid.NewGuid():N}");
        Directory.CreateDirectory(project);
        await File.WriteAllTextAsync(Path.Combine(project, "Example.csproj"), "<Project />", TestContext.Current.CancellationToken);
        try
        {
            var command = PublishCommand.Create(
                ["migrate:publish", "--package", packageId, "--project", project], _ => { });

            Assert.NotEqual(0, await command.RunAsync());
            Assert.NotNull(command.Error);
            Assert.False(Directory.Exists(Path.Combine(project, "Database", "Migrations")));
        }
        finally
        {
            Directory.Delete(project, true);
        }
    }

    [Fact]
    public async Task Publish_MissingResource_CreatesNoOutput()
    {
        var project = Path.Combine(Path.GetTempPath(), $"laravel-publish-{Guid.NewGuid():N}");
        Directory.CreateDirectory(project);
        await File.WriteAllTextAsync(Path.Combine(project, "Example.csproj"), "<Project />", TestContext.Current.CancellationToken);
        try
        {
            var command = PublishCommand.Create(["migrate:publish", "--package", "example-package", "--project", project], builder =>
            {
                builder.NativeBuilder.Services.AddPackageMigrations("example-package", typeof(PackagePublishedItems));
                builder.NativeBuilder.Services.AddPackageMigrationSources("example-package",
                    new MigrationSource(20261211001, typeof(PackagePublishedItems).Assembly, "missing.resource"));
            });

            Assert.NotEqual(0, await command.RunAsync());
            Assert.NotNull(command.Error);
            Assert.False(Directory.Exists(Path.Combine(project, "Database", "Migrations")));
        }
        finally
        {
            Directory.Delete(project, true);
        }
    }

    [Fact]
    public async Task Publish_ConfigurationFailure_IsRecorded()
    {
        var error = new InvalidOperationException("configuration failed");
        var command = PublishCommand.Create(
            ["migrate:publish", "--package", "package", "--project", "project"], _ => throw error);

        Assert.NotEqual(0, await command.RunAsync());
        Assert.Same(error, command.Error);
    }

    [Fact]
    public async Task Publish_EmptyPackage_ReportsValidationFailureWithoutConfiguring()
    {
        using var output = new StringWriter();
        var configured = false;
        var command = new CommandDispatcher(
            new ApplicationOptions(["migrate:publish", "--package", "", "--project", "project"]),
            _ => configured = true, output);

        Assert.NotEqual(0, await command.RunAsync());
        Assert.False(configured);
        Assert.Contains("validation failed: ArgumentException", output.ToString());
    }

    [Fact]
    public async Task Publish_PublicStartup_ReportsConfigurationFailure()
    {
        var original = Console.Error;
        using var output = new StringWriter();
        try
        {
            Console.SetError(output);
            var result = await Application.RunAsync(
                ["migrate:publish", "--package", "package", "--project", "project"],
                _ => throw new InvalidOperationException("private-configuration-error"));
            Assert.NotEqual(0, result);
            Assert.Contains("inspect the reported paths for incomplete files before retrying", output.ToString());
            Assert.Contains("configuration", output.ToString());
            Assert.Contains(nameof(InvalidOperationException), output.ToString());
            Assert.DoesNotContain("private-configuration-error", output.ToString());
        }
        finally
        {
            Console.SetError(original);
        }
    }

    [Fact]
    public async Task Publish_ProviderRegistrationFailure_IsRecordedWithoutBoot()
    {
        var command = PublishCommand.Create(
            ["migrate:publish", "--package", "package", "--project", "project"], builder => builder.WithProvider<FailingPublicationProvider>());

        Assert.NotEqual(0, await command.RunAsync());
        var error = Assert.IsType<InvalidOperationException>(command.Error);
        Assert.Contains("registration", error.Message);
        Assert.IsType<InvalidOperationException>(error.InnerException);
    }

    [Fact]
    public async Task Publish_ResourceReadAndDisposeFail_PreservesBothWithoutOutputs()
    {
        var project = Path.Combine(Path.GetTempPath(), $"laravel-publish-{Guid.NewGuid():N}");
        Directory.CreateDirectory(project);
        await File.WriteAllTextAsync(Path.Combine(project, "Example.csproj"), "<Project />", TestContext.Current.CancellationToken);
        try
        {
            var readError = new IOException("read failed");
            var disposeError = new IOException("dispose failed");
            var assembly = new FailingMigrationResourceAssembly(readError, disposeError);
            var command = PublishCommand.Create(["migrate:publish", "--package", "example-package", "--project", project], builder =>
            {
                builder.NativeBuilder.Services.AddPackageMigrations("example-package", typeof(PackagePublishedItems));
                builder.NativeBuilder.Services.AddPackageMigrationSources("example-package",
                    new MigrationSource(20261211001, assembly, "migration.cs.txt"));
            });

            Assert.NotEqual(0, await command.RunAsync());
            var error = Assert.IsType<AggregateException>(command.Error);
            Assert.Equal([readError, disposeError], error.InnerExceptions);
            Assert.False(Directory.Exists(Path.Combine(project, "Database", "Migrations")));
        }
        finally
        {
            Directory.Delete(project, true);
        }
    }

    [Fact]
    public async Task Publish_InvalidUtf8_CreatesNoOutput()
    {
        var project = Path.Combine(Path.GetTempPath(), $"laravel-publish-{Guid.NewGuid():N}");
        Directory.CreateDirectory(project);
        await File.WriteAllTextAsync(Path.Combine(project, "Example.csproj"), "<Project />", TestContext.Current.CancellationToken);
        try
        {
            var command = PublishCommand.Create(["migrate:publish", "--package", "example-package", "--project", project], builder =>
            {
                builder.NativeBuilder.Services.AddPackageMigrations("example-package", typeof(PackagePublishedItems));
                builder.NativeBuilder.Services.AddPackageMigrationSources("example-package",
                    new MigrationSource(20261211001, new InvalidUtf8MigrationResourceAssembly(), "migration.cs.txt"));
            });

            Assert.NotEqual(0, await command.RunAsync());
            Assert.IsType<System.Text.DecoderFallbackException>(command.Error);
            Assert.False(Directory.Exists(Path.Combine(project, "Database", "Migrations")));
        }
        finally
        {
            Directory.Delete(project, true);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Publish_SymbolicLinkPath_RejectsBeforeWriting(bool dangling)
    {
        var project = Path.Combine(Path.GetTempPath(), $"laravel-publish-{Guid.NewGuid():N}");
        Directory.CreateDirectory(project);
        await File.WriteAllTextAsync(Path.Combine(project, "Example.csproj"), "<Project />", TestContext.Current.CancellationToken);
        try
        {
            var target = Path.Combine(project, "target");
            Directory.CreateDirectory(Path.Combine(project, "Database"));
            if (!dangling)
                Directory.CreateDirectory(target);
            Directory.CreateSymbolicLink(Path.Combine(project, "Database", "Migrations"), target);
            var command = PublishCommand.Create(
                ["migrate:publish", "--package", "laravel.examplepackage", "--project", project],
                builder => builder.WithProvider<ExamplePackageServiceProvider>());

            Assert.NotEqual(0, await command.RunAsync());
            Assert.IsType<InvalidOperationException>(command.Error);
            Assert.False(Directory.Exists(Path.Combine(target, "Packages")));
        }
        finally
        {
            Directory.Delete(project, true);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Publish_SymbolicLinkTarget_RejectsWithoutOverwriting(bool dangling)
    {
        var project = Path.Combine(Path.GetTempPath(), $"laravel-publish-{Guid.NewGuid():N}");
        var directory = Path.Combine(project, "Database", "Migrations");
        Directory.CreateDirectory(directory);
        await File.WriteAllTextAsync(Path.Combine(project, "Example.csproj"), "<Project />", TestContext.Current.CancellationToken);
        try
        {
            var target = Path.Combine(project, "target.txt");
            if (!dangling)
                await File.WriteAllTextAsync(target, "original", TestContext.Current.CancellationToken);
            var output = Path.Combine(directory, "20261210083001_CreatePackageWidgets.cs");
            File.CreateSymbolicLink(output, target);
            var services = new ServiceCollection();
            services.AddPackageMigrations(typeof(CreatePackageWidgets));
            services.AddPackageMigrationSources("laravel.examplepackage",
                new MigrationSource(20261211002, typeof(CreatePackageWidgets).Assembly,
                    "CreatePackageWidgets", PackageMigrationSource));

            var error = await Assert.ThrowsAsync<InvalidOperationException>(() => MigrationPublisher.PublishAsync(
                services, "laravel.examplepackage", project,
                path => new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None),
                new DateTime(2026, 12, 10, 8, 30, 0, DateTimeKind.Utc)));
            Assert.IsType<InvalidOperationException>(error.InnerException ?? error);
            if (dangling)
                Assert.False(File.Exists(target));
            else
                Assert.Equal("original", await File.ReadAllTextAsync(target, TestContext.Current.CancellationToken));
        }
        finally
        {
            Directory.Delete(project, true);
        }
    }

    [Fact]
    public async Task Publish_MultipleSources_CopiesEachSource()
    {
        var project = Path.Combine(Path.GetTempPath(), $"laravel-publish-{Guid.NewGuid():N}");
        Directory.CreateDirectory(project);
        await File.WriteAllTextAsync(Path.Combine(project, "Example.csproj"), "<Project />", TestContext.Current.CancellationToken);
        try
        {
            var assembly = new MultipleMigrationResourceAssembly();
            var command = PublishCommand.Create(["migrate:publish", "--package", "example-package", "--project", project], builder =>
            {
                builder.NativeBuilder.Services.AddPackageMigrations("example-package", typeof(PackagePublishedItems), typeof(PackagePublishedOther));
                builder.NativeBuilder.Services.AddPackageMigrationSources("example-package",
                    new MigrationSource(20261211001, assembly, "first.cs.txt"),
                    new MigrationSource(20261211003, assembly, "second.cs.txt"));
            });

            Assert.Equal(0, await command.RunAsync());
            var directory = Path.Combine(project, "Database", "Migrations");
            Assert.Equal("first source", await File.ReadAllTextAsync(Path.Combine(directory, "20261211001_PackagePublishedItems.cs"), TestContext.Current.CancellationToken));
            Assert.Equal("second source", await File.ReadAllTextAsync(Path.Combine(directory, "20261211003_PackagePublishedOther.cs"), TestContext.Current.CancellationToken));
        }
        finally
        {
            Directory.Delete(project, true);
        }
    }

    [Fact]
    public async Task Publish_UnmatchedSecondSource_RejectsBeforeWritingFirst()
    {
        var project = Path.Combine(Path.GetTempPath(), $"laravel-publish-{Guid.NewGuid():N}");
        Directory.CreateDirectory(project);
        await File.WriteAllTextAsync(Path.Combine(project, "Example.csproj"), "<Project />", TestContext.Current.CancellationToken);
        try
        {
            var assembly = new MultipleMigrationResourceAssembly();
            var command = PublishCommand.Create(["migrate:publish", "--package", "example-package", "--project", project], builder =>
            {
                builder.NativeBuilder.Services.AddPackageMigrations("example-package", typeof(PackagePublishedItems));
                builder.NativeBuilder.Services.AddPackageMigrationSources("example-package",
                    new MigrationSource(20261211001, assembly, "first.cs.txt"),
                    new MigrationSource(20261211003, assembly, "second.cs.txt"));
            });

            Assert.NotEqual(0, await command.RunAsync());
            Assert.IsType<InvalidOperationException>(command.Error);
            Assert.False(Directory.Exists(Path.Combine(project, "Database", "Migrations")));
        }
        finally
        {
            Directory.Delete(project, true);
        }
    }

    [Fact]
    public async Task Publish_ExistingOutput_OnlySkipsRegularFile()
    {
        var project = Path.Combine(Path.GetTempPath(), $"laravel-publish-{Guid.NewGuid():N}");
        var directory = Path.Combine(project, "Database", "Migrations");
        Directory.CreateDirectory(directory);
        await File.WriteAllTextAsync(Path.Combine(project, "Example.csproj"), "<Project />", TestContext.Current.CancellationToken);
        try
        {
            var existing = Path.Combine(directory, "20261211003_PackagePublishedOther.cs");
            if (OperatingSystem.IsWindows())
                await File.WriteAllTextAsync(existing, "existing", TestContext.Current.CancellationToken);
            else
                Assert.Equal(0, UnixSpecialFiles.CreateFifo(existing, 384));

            var assembly = new MultipleMigrationResourceAssembly();
            var command = PublishCommand.Create(["migrate:publish", "--package", "example-package", "--project", project], builder =>
            {
                builder.NativeBuilder.Services.AddPackageMigrations("example-package", typeof(PackagePublishedItems), typeof(PackagePublishedOther));
                builder.NativeBuilder.Services.AddPackageMigrationSources("example-package",
                    new MigrationSource(20261211001, assembly, "first.cs.txt"),
                    new MigrationSource(20261211003, assembly, "second.cs.txt"));
            });

            var result = await command.RunAsync();

            var first = Path.Combine(directory, "20261211001_PackagePublishedItems.cs");
            if (OperatingSystem.IsWindows())
            {
                Assert.Equal(0, result);
                Assert.Equal("existing", await File.ReadAllTextAsync(existing, TestContext.Current.CancellationToken));
                Assert.True(File.Exists(first));
            }
            else
            {
                Assert.NotEqual(0, result);
                Assert.IsType<InvalidOperationException>(command.Error);
                Assert.False(File.Exists(first));
            }
        }
        finally
        {
            Directory.Delete(project, true);
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Publish_ProviderOrder_RegistersWithoutBootAndForwardsHostArguments(bool packageFirst)
    {
        var project = Path.Combine(Path.GetTempPath(), $"laravel-publish-{Guid.NewGuid():N}");
        Directory.CreateDirectory(project);
        await File.WriteAllTextAsync(Path.Combine(project, "Example.csproj"), "<Project />", TestContext.Current.CancellationToken);
        try
        {
            var events = new MigrationProviderEvents();
            string? forwarded = null;
            var command = PublishCommand.Create(
                ["migrate:publish", "--package", "laravel.examplepackage", "--project", project, "--", "Example=forwarded"], builder =>
                {
                    forwarded = builder.NativeBuilder.Configuration["Example"];
                    builder.NativeBuilder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
                    {
                        ["ConnectionStrings:DefaultConnection"] = $"Data Source={Path.Combine(project, "unused.db")}"
                    });
                    builder.NativeBuilder.Services.AddSingleton(events);
                    builder.NativeBuilder.Services.AddSingleton<FluentMigrator.Runner.IMigrationRunner>(_ =>
                        throw new InvalidOperationException("Runner must not be resolved."));
                    builder.NativeBuilder.Services.AddSingleton<Microsoft.Extensions.Hosting.IHostedService>(_ =>
                        throw new InvalidOperationException("Hosted service must not be resolved."));
                    if (packageFirst)
                        builder.WithProvider<ExamplePackageServiceProvider>().WithProvider<ApplicationMigrationServiceProvider>();
                    else
                        builder.WithProvider<ApplicationMigrationServiceProvider>().WithProvider<ExamplePackageServiceProvider>();
                });

            Assert.Equal(0, await command.RunAsync());
            Assert.Equal("forwarded", forwarded);
            Assert.Equal(["application register"], events.Calls);
            Assert.False(File.Exists(Path.Combine(project, "unused.db")));
        }
        finally
        {
            Directory.Delete(project, true);
        }
    }
}
