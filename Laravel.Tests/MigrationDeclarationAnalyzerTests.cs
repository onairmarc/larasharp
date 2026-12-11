using System.Collections.Immutable;
using Laravel.Database;
using Laravel.Generators;
using Laravel.Tests.TestSupport;
using Microsoft.Data.Sqlite;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Laravel.Tests;

public class MigrationDeclarationAnalyzerTests
{
    [Theory]
    [InlineData("[MigrationVersion(1, \"valid-id\")]", 0)]
    [InlineData("[MigrationVersion(1, \"INVALID\")]", 1)]
    [InlineData("[TimestampedMigration(2026, 12, 10, 8, 30, \"valid-id\")]", 0)]
    [InlineData("[TimestampedMigration(2026, 12, 10, 8, 30, \"Invalid\")]", 1)]
    [InlineData("[ReorderedMigration(\"valid-id\", 1)]", 0)]
    [InlineData("[FixedMigration(1)]", 0)]
    [InlineData("[PublishedMigration<Example>][MigrationVersion(1, \"valid-id\")]", 0)]
    [InlineData("[PublishedMigration<Example>]", 1)]
    public async Task Analyzer_InvalidIdentity_ReportsDiagnostic(string attributes, int expected)
    {
        var source = $$"""
                       using Laravel.Database;
                       {{attributes}}
                       public class Example : Migration
                       {
                           public override void Up(MigrationOperations operations) { }
                           public override void Down(MigrationOperations operations) { }
                       }
                       class ReorderedMigrationAttribute(string id, long version) : MigrationVersionAttribute(version, id);
                       class FixedMigrationAttribute(long version) : MigrationVersionAttribute(version, "fixed-id");
                       """;
        var compilation = ServiceRegistryCompilation.Generate(source, false).Compilation;
        Assert.DoesNotContain(compilation.GetDiagnostics(TestContext.Current.CancellationToken),
            diagnostic => diagnostic.Severity == Microsoft.CodeAnalysis.DiagnosticSeverity.Error);

        var diagnostics = await compilation.WithAnalyzers(ImmutableArray.Create<DiagnosticAnalyzer>(new MigrationDeclarationAnalyzer()))
            .GetAnalyzerDiagnosticsAsync(TestContext.Current.CancellationToken);

        Assert.Equal(expected, diagnostics.Count(diagnostic => diagnostic.Id == "LARAVEL003"));
    }

    [Fact]
    public async Task Analyzer_PartialsAndDuplicate_ReportsEachSymbolOnce()
    {
        const string source = """
                              using Laravel.Database;
                              public class PackageCreate : Migration
                              {
                                  public override void Up(MigrationOperations operations) { }
                                  public override void Down(MigrationOperations operations) { }
                              }
                              [PublishedMigration<PackageCreate>][MigrationVersion(1, "same")]
                              public partial class First : Migration
                              {
                                  public override void Up(MigrationOperations operations) { }
                                  public override void Down(MigrationOperations operations) { }
                              }
                              public partial class First { }
                              [PublishedMigration<PackageCreate>][MigrationVersion(2, "same")]
                              public class Second : Migration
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

    [Fact]
    public async Task Analyzer_CustomVersionAttributes_DoNotInferPublishedIdentity()
    {
        const string source = """
                              using Laravel.Database;
                              class CustomVersionAttribute(string id, string label) : MigrationVersionAttribute(1, id);
                              [PublishedMigration<First>][CustomVersion("first", "same")]
                              public class First : Migration
                              {
                                  public override void Up(MigrationOperations operations) { }
                                  public override void Down(MigrationOperations operations) { }
                              }
                              [PublishedMigration<Second>][CustomVersion("second", "same")]
                              public class Second : Migration
                              {
                                  public override void Up(MigrationOperations operations) { }
                                  public override void Down(MigrationOperations operations) { }
                              }
                              """;
        var compilation = ServiceRegistryCompilation.Generate(source, false).Compilation;
        Assert.DoesNotContain(compilation.GetDiagnostics(TestContext.Current.CancellationToken),
            diagnostic => diagnostic.Severity == Microsoft.CodeAnalysis.DiagnosticSeverity.Error);

        var diagnostics = await compilation.WithAnalyzers(ImmutableArray.Create<DiagnosticAnalyzer>(new MigrationDeclarationAnalyzer()))
            .GetAnalyzerDiagnosticsAsync(TestContext.Current.CancellationToken);

        Assert.DoesNotContain(diagnostics, diagnostic => diagnostic.Id is "LARAVEL003" or "LARAVEL004");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public async Task CustomVersionAttributes_RuntimeValidatesActualIdentity(int scenario)
    {
        var connectionString = $"Data Source={Guid.NewGuid():N};Mode=Memory;Cache=Shared";
        await using var connection = new SqliteConnection(connectionString);
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        var builder = Application.Configure([]).WithDatabase<DatabaseRegistrationTests.TestContext>(
            options => options.UseSqlite(connectionString),
            options =>
            {
                options.UseProvider(new SqliteMigrationProvider(), connectionString);
                if (scenario == 1)
                    options.AddMigration<InvalidCustomMigration>();
                else
                    options.AddMigration<ValidCustomMigration>();
                if (scenario == 2)
                    options.AddMigration<DuplicateCustomMigration>();
            });
        await using var app = await builder.BuildAsync();
        var coordinator = app.NativeApp.Services.GetRequiredService<MigrationCoordinator>();

        if (scenario == 0)
            await coordinator.MigrateUpAsync(TestContext.Current.CancellationToken);
        else
            await Assert.ThrowsAsync<InvalidOperationException>(() => coordinator.MigrateUpAsync(TestContext.Current.CancellationToken));

        await using var sql = connection.CreateCommand();
        sql.CommandText = scenario == 0
            ? "SELECT COUNT(*) FROM migration_identities WHERE migration_id = 'custom-id'"
            : "SELECT COUNT(*) FROM sqlite_master WHERE name = 'migration_identities'";
        Assert.Equal(scenario == 0 ? 1L : 0L, await sql.ExecuteScalarAsync(TestContext.Current.CancellationToken));
    }

    public sealed class CustomVersionAttribute(string id, long version) : MigrationVersionAttribute(version, id);

    [CustomVersion("custom-id", 20261219001)]
    public sealed class ValidCustomMigration : Migration
    {
        public override void Up(MigrationOperations operations) { }
        public override void Down(MigrationOperations operations) { }
    }

    [CustomVersion("INVALID", 20261219002)]
    public sealed class InvalidCustomMigration : Migration
    {
        public override void Up(MigrationOperations operations) { }
        public override void Down(MigrationOperations operations) { }
    }

    [CustomVersion("custom-id", 20261219003)]
    public sealed class DuplicateCustomMigration : Migration
    {
        public override void Up(MigrationOperations operations) { }
        public override void Down(MigrationOperations operations) { }
    }
}
