using FluentMigrator.Expressions;
using FluentMigrator.Infrastructure;
using FluentMigrator.Runner;
using FluentMigrator.Runner.Generators;
using FluentMigrator.Runner.Generators.MySql;
using FluentMigrator.Runner.Generators.Postgres;
using FluentMigrator.Runner.Processors.Postgres;
using Laravel.Database;
using Laravel.Tests.TestSupport;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Laravel.Tests;

public class OwnedSchemaDialectTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CreatePrimaryKey_OwnedExpression_GeneratesProviderSql(bool postgres)
    {
        var connectionString = $"Data Source={Guid.NewGuid():N};Mode=Memory;Cache=Shared";
        var builder = Application.Configure([]).WithDatabase<DatabaseRegistrationTests.TestContext>(
            options => options.UseSqlite(connectionString),
            options =>
            {
                options.UseProvider(new SqliteMigrationProvider(), connectionString);
                options.AddMigration<OwnedCreatePrimaryKeyMigration>();
            });
        await using var app = await builder.BuildAsync();
        await using var scope = app.NativeApp.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var migration = services.GetRequiredService<IMigrationInformationLoader>().LoadMigrations().Values.Single().Migration;
        var context = new MigrationContext(services.GetRequiredService<FluentMigrator.IQuerySchema>(), services, connectionString);

        migration.GetUpExpressions(context);

        var expression = Assert.IsType<CreateConstraintExpression>(Assert.Single(context.Expressions));
        Assert.True(expression.Constraint.IsPrimaryKeyConstraint);
        var sql = postgres
            ? new Postgres15_0Generator(new PostgresQuoter(new PostgresOptions())).Generate(expression)
            : new MySql8Generator().Generate(expression);
        Assert.Contains("create_constraint_source", sql);
        Assert.Contains("create_primary", sql);
        Assert.Contains("id", sql);
        Assert.Contains("PRIMARY KEY", sql, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DeletePrimaryKey_OwnedExpression_GeneratesProviderSql(bool postgres)
    {
        var connectionString = $"Data Source={Guid.NewGuid():N};Mode=Memory;Cache=Shared";
        var builder = Application.Configure([]).WithDatabase<DatabaseRegistrationTests.TestContext>(
            options => options.UseSqlite(connectionString),
            options =>
            {
                options.UseProvider(new SqliteMigrationProvider(), connectionString);
                options.AddMigration<OwnedDeletePrimaryKeyMigration>();
            });
        await using var app = await builder.BuildAsync();
        await using var scope = app.NativeApp.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var migration = services.GetRequiredService<IMigrationInformationLoader>().LoadMigrations().Values.Single().Migration;
        var context = new MigrationContext(services.GetRequiredService<FluentMigrator.IQuerySchema>(), services, connectionString);

        migration.GetUpExpressions(context);

        var expression = Assert.IsType<DeleteConstraintExpression>(Assert.Single(context.Expressions));
        Assert.True(expression.Constraint.IsPrimaryKeyConstraint);
        var sql = postgres
            ? new Postgres15_0Generator(new PostgresQuoter(new PostgresOptions())).Generate(expression)
            : new MySql8Generator().Generate(expression);
        Assert.Contains("delete_constraint_source", sql);
        Assert.Contains(postgres ? "delete_primary" : "PRIMARY KEY", sql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("DROP", sql, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AlterColumn_OwnedExpression_GeneratesProviderSql(bool postgres)
    {
        var connectionString = $"Data Source={Guid.NewGuid():N};Mode=Memory;Cache=Shared";
        var builder = Application.Configure([]).WithDatabase<DatabaseRegistrationTests.TestContext>(
            options => options.UseSqlite(connectionString),
            options =>
            {
                options.UseProvider(new SqliteMigrationProvider(), connectionString);
                options.AddMigration<OwnedAlterColumnMigration>();
            });
        await using var app = await builder.BuildAsync();
        await using var scope = app.NativeApp.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var migration = services.GetRequiredService<IMigrationInformationLoader>().LoadMigrations().Values.Single().Migration;
        var context = new MigrationContext(services.GetRequiredService<FluentMigrator.IQuerySchema>(), services, connectionString);

        migration.GetUpExpressions(context);

        var expression = Assert.IsType<AlterColumnExpression>(Assert.Single(context.Expressions));
        var sql = postgres
            ? new Postgres15_0Generator(new PostgresQuoter(new PostgresOptions())).Generate(expression)
            : new MySql8Generator().Generate(expression);
        Assert.Contains("alter_column_test", sql);
        Assert.Contains("name", sql);
        Assert.Contains("120", sql);
        Assert.Contains("NOT NULL", sql, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task CreateSequence_OwnedExpression_GeneratesPostgresSql()
    {
        var connectionString = $"Data Source={Guid.NewGuid():N};Mode=Memory;Cache=Shared";
        var builder = Application.Configure([]).WithDatabase<DatabaseRegistrationTests.TestContext>(
            options => options.UseSqlite(connectionString),
            options =>
            {
                options.UseProvider(new SqliteMigrationProvider(), connectionString);
                options.AddMigration<OwnedCreateSequenceMigration>();
            });
        await using var app = await builder.BuildAsync();
        await using var scope = app.NativeApp.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var migration = services.GetRequiredService<IMigrationInformationLoader>().LoadMigrations().Values.Single().Migration;
        var context = new MigrationContext(services.GetRequiredService<FluentMigrator.IQuerySchema>(), services, connectionString);

        migration.GetUpExpressions(context);

        var expression = Assert.IsType<CreateSequenceExpression>(Assert.Single(context.Expressions));
        var sql = new Postgres15_0Generator(new PostgresQuoter(new PostgresOptions())).Generate(expression);
        Assert.Contains("owned_sequence", sql);
        Assert.Contains("INCREMENT", sql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("CYCLE", sql, StringComparison.OrdinalIgnoreCase);
        var mysql = new MySql8Generator { CompatibilityMode = CompatibilityMode.STRICT };
        Assert.Throws<FluentMigrator.Exceptions.DatabaseOperationNotSupportedException>(() => mysql.Generate(expression));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CreateForeignKey_OwnedExpression_GeneratesProviderSql(bool postgres)
    {
        var connectionString = $"Data Source={Guid.NewGuid():N};Mode=Memory;Cache=Shared";
        var builder = Application.Configure([]).WithDatabase<DatabaseRegistrationTests.TestContext>(
            options => options.UseSqlite(connectionString),
            options =>
            {
                options.UseProvider(new SqliteMigrationProvider(), connectionString);
                options.AddMigration<OwnedCreateForeignKeyMigration>();
            });
        await using var app = await builder.BuildAsync();
        await using var scope = app.NativeApp.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var migration = services.GetRequiredService<IMigrationInformationLoader>().LoadMigrations().Values.Single().Migration;
        var context = new MigrationContext(services.GetRequiredService<FluentMigrator.IQuerySchema>(), services, connectionString);

        migration.GetUpExpressions(context);

        var expression = Assert.IsType<CreateForeignKeyExpression>(Assert.Single(context.Expressions));
        var sql = postgres
            ? new Postgres15_0Generator(new PostgresQuoter(new PostgresOptions())).Generate(expression)
            : new MySql8Generator().Generate(expression);
        Assert.Contains("fk_owned", sql);
        Assert.Contains("parent_id", sql);
        Assert.Contains("CASCADE", sql, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DeleteIndex_OwnedExpression_GeneratesProviderSql(bool postgres)
    {
        var connectionString = $"Data Source={Guid.NewGuid():N};Mode=Memory;Cache=Shared";
        var builder = Application.Configure([]).WithDatabase<DatabaseRegistrationTests.TestContext>(
            options => options.UseSqlite(connectionString),
            options =>
            {
                options.UseProvider(new SqliteMigrationProvider(), connectionString);
                options.AddMigration<OwnedDeleteIndexMigration>();
            });
        await using var app = await builder.BuildAsync();
        await using var scope = app.NativeApp.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var migration = services.GetRequiredService<IMigrationInformationLoader>().LoadMigrations().Values.Single().Migration;
        var context = new MigrationContext(services.GetRequiredService<FluentMigrator.IQuerySchema>(), services, connectionString);

        migration.GetUpExpressions(context);

        var expression = Assert.IsType<DeleteIndexExpression>(Assert.Single(context.Expressions));
        var sql = postgres
            ? new Postgres15_0Generator(new PostgresQuoter(new PostgresOptions())).Generate(expression)
            : new MySql8Generator().Generate(expression);
        Assert.Contains("delete_test_index", sql);
        Assert.Contains("DROP INDEX", sql, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task DeleteSequence_OwnedExpression_UsesProviderSpecificGeneration()
    {
        var connectionString = $"Data Source={Guid.NewGuid():N};Mode=Memory;Cache=Shared";
        var builder = Application.Configure([]).WithDatabase<DatabaseRegistrationTests.TestContext>(
            options => options.UseSqlite(connectionString),
            options =>
            {
                options.UseProvider(new SqliteMigrationProvider(), connectionString);
                options.AddMigration<OwnedDeleteSequenceMigration>();
            });
        await using var app = await builder.BuildAsync();
        await using var scope = app.NativeApp.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var migration = services.GetRequiredService<IMigrationInformationLoader>().LoadMigrations().Values.Single().Migration;
        var context = new MigrationContext(services.GetRequiredService<FluentMigrator.IQuerySchema>(), services, connectionString);

        migration.GetUpExpressions(context);

        var expression = Assert.IsType<DeleteSequenceExpression>(Assert.Single(context.Expressions));
        var sql = new Postgres15_0Generator(new PostgresQuoter(new PostgresOptions())).Generate(expression);
        Assert.Contains("DROP SEQUENCE", sql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("owned_sequence", sql);
        var mysql = new MySql8Generator { CompatibilityMode = CompatibilityMode.STRICT };
        Assert.Throws<FluentMigrator.Exceptions.DatabaseOperationNotSupportedException>(() => mysql.Generate(expression));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DeleteColumn_OwnedExpression_GeneratesProviderSql(bool postgres)
    {
        var connectionString = $"Data Source={Guid.NewGuid():N};Mode=Memory;Cache=Shared";
        var builder = Application.Configure([]).WithDatabase<DatabaseRegistrationTests.TestContext>(
            options => options.UseSqlite(connectionString),
            options =>
            {
                options.UseProvider(new SqliteMigrationProvider(), connectionString);
                options.AddMigration<OwnedDeleteColumnMigration>();
            });
        await using var app = await builder.BuildAsync();
        await using var scope = app.NativeApp.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var migration = services.GetRequiredService<IMigrationInformationLoader>().LoadMigrations().Values.Single().Migration;
        var context = new MigrationContext(services.GetRequiredService<FluentMigrator.IQuerySchema>(), services, connectionString);

        migration.GetUpExpressions(context);

        var expression = Assert.IsType<DeleteColumnExpression>(Assert.Single(context.Expressions));
        var sql = postgres
            ? new Postgres15_0Generator(new PostgresQuoter(new PostgresOptions())).Generate(expression)
            : new MySql8Generator().Generate(expression);
        Assert.Contains("delete_column_source", sql);
        Assert.Contains("discarded", sql);
        Assert.Contains("DROP", sql, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task UniqueConstraint_UpAndDown_GenerateProviderSql(bool postgres)
    {
        var connectionString = $"Data Source={Guid.NewGuid():N};Mode=Memory;Cache=Shared";
        var builder = Application.Configure([]).WithDatabase<DatabaseRegistrationTests.TestContext>(
            options => options.UseSqlite(connectionString),
            options =>
            {
                options.UseProvider(new SqliteMigrationProvider(), connectionString);
                options.AddMigration<OwnedCreateConstraintMigration>();
            });
        await using var app = await builder.BuildAsync();
        await using var scope = app.NativeApp.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var migration = services.GetRequiredService<IMigrationInformationLoader>().LoadMigrations().Values.Single().Migration;
        var schema = services.GetRequiredService<FluentMigrator.IQuerySchema>();
        var up = new MigrationContext(schema, services, connectionString);
        var down = new MigrationContext(schema, services, connectionString);

        migration.GetUpExpressions(up);
        migration.GetDownExpressions(down);

        var create = Assert.IsType<CreateConstraintExpression>(Assert.Single(up.Expressions));
        var delete = Assert.IsType<DeleteConstraintExpression>(Assert.Single(down.Expressions));
        var postgresGenerator = new Postgres15_0Generator(new PostgresQuoter(new PostgresOptions()));
        var mysqlGenerator = new MySql8Generator();
        var createSql = postgres ? postgresGenerator.Generate(create) : mysqlGenerator.Generate(create);
        var deleteSql = postgres ? postgresGenerator.Generate(delete) : mysqlGenerator.Generate(delete);
        Assert.Contains("create_unique", createSql);
        Assert.Contains("create_constraint_source", createSql);
        Assert.Contains("name", createSql);
        Assert.Contains("create_unique", deleteSql);
        Assert.Contains("create_constraint_source", deleteSql);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DeleteDefault_OwnedExpression_GeneratesProviderSql(bool postgres)
    {
        var connectionString = $"Data Source={Guid.NewGuid():N};Mode=Memory;Cache=Shared";
        var builder = Application.Configure([]).WithDatabase<DatabaseRegistrationTests.TestContext>(
            options => options.UseSqlite(connectionString),
            options =>
            {
                options.UseProvider(new SqliteMigrationProvider(), connectionString);
                options.AddMigration<OwnedDeleteDefaultMigration>();
            });
        await using var app = await builder.BuildAsync();
        await using var scope = app.NativeApp.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var migration = services.GetRequiredService<IMigrationInformationLoader>().LoadMigrations().Values.Single().Migration;
        var context = new MigrationContext(services.GetRequiredService<FluentMigrator.IQuerySchema>(), services, connectionString);

        migration.GetUpExpressions(context);

        var expression = Assert.IsType<DeleteDefaultConstraintExpression>(Assert.Single(context.Expressions));
        var sql = postgres
            ? new Postgres15_0Generator(new PostgresQuoter(new PostgresOptions())).Generate(expression)
            : new MySql8Generator().Generate(expression);
        Assert.Contains("delete_constraint_source", sql);
        Assert.Contains("id", sql);
        Assert.Contains("DROP DEFAULT", sql, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Schema_UpAndDown_UseProviderSpecificGeneration()
    {
        var connectionString = $"Data Source={Guid.NewGuid():N};Mode=Memory;Cache=Shared";
        var builder = Application.Configure([]).WithDatabase<DatabaseRegistrationTests.TestContext>(
            options => options.UseSqlite(connectionString),
            options =>
            {
                options.UseProvider(new SqliteMigrationProvider(), connectionString);
                options.AddMigration<OwnedCreateSchemaMigration>();
            });
        await using var app = await builder.BuildAsync();
        await using var scope = app.NativeApp.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var migration = services.GetRequiredService<IMigrationInformationLoader>().LoadMigrations().Values.Single().Migration;
        var schema = services.GetRequiredService<FluentMigrator.IQuerySchema>();
        var up = new MigrationContext(schema, services, connectionString);
        var down = new MigrationContext(schema, services, connectionString);

        migration.GetUpExpressions(up);
        migration.GetDownExpressions(down);

        var create = Assert.IsType<CreateSchemaExpression>(Assert.Single(up.Expressions));
        var delete = Assert.IsType<DeleteSchemaExpression>(Assert.Single(down.Expressions));
        var postgres = new Postgres15_0Generator(new PostgresQuoter(new PostgresOptions()));
        Assert.Contains("owned_schema", postgres.Generate(create));
        Assert.Contains("owned_schema", postgres.Generate(delete));
        var mysql = new MySql8Generator { CompatibilityMode = CompatibilityMode.STRICT };
        Assert.Throws<FluentMigrator.Exceptions.DatabaseOperationNotSupportedException>(() => mysql.Generate(create));
        Assert.Throws<FluentMigrator.Exceptions.DatabaseOperationNotSupportedException>(() => mysql.Generate(delete));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DeleteForeignKey_OwnedExpression_GeneratesProviderSql(bool postgres)
    {
        var connectionString = $"Data Source={Guid.NewGuid():N};Mode=Memory;Cache=Shared";
        var builder = Application.Configure([]).WithDatabase<DatabaseRegistrationTests.TestContext>(
            options => options.UseSqlite(connectionString),
            options =>
            {
                options.UseProvider(new SqliteMigrationProvider(), connectionString);
                options.AddMigration<OwnedDeleteForeignKeyMigration>();
            });
        await using var app = await builder.BuildAsync();
        await using var scope = app.NativeApp.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var migration = services.GetRequiredService<IMigrationInformationLoader>().LoadMigrations().Values.Single().Migration;
        var context = new MigrationContext(services.GetRequiredService<FluentMigrator.IQuerySchema>(), services, connectionString);

        migration.GetUpExpressions(context);

        var expression = Assert.IsType<DeleteForeignKeyExpression>(Assert.Single(context.Expressions));
        var sql = postgres
            ? new Postgres15_0Generator(new PostgresQuoter(new PostgresOptions())).Generate(expression)
            : new MySql8Generator().Generate(expression);
        Assert.Contains("delete_constraint_source", sql);
        Assert.Contains("delete_foreign", sql);
        Assert.Contains("DROP", sql, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task AlterSchema_OwnedExpression_UsesProviderSpecificGeneration()
    {
        var connectionString = $"Data Source={Guid.NewGuid():N};Mode=Memory;Cache=Shared";
        var builder = Application.Configure([]).WithDatabase<DatabaseRegistrationTests.TestContext>(
            options => options.UseSqlite(connectionString),
            options =>
            {
                options.UseProvider(new SqliteMigrationProvider(), connectionString);
                options.AddMigration<OwnedAlterSchemaMigration>();
            });
        await using var app = await builder.BuildAsync();
        await using var scope = app.NativeApp.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var migration = services.GetRequiredService<IMigrationInformationLoader>().LoadMigrations().Values.Single().Migration;
        var context = new MigrationContext(services.GetRequiredService<FluentMigrator.IQuerySchema>(), services, connectionString);

        migration.GetUpExpressions(context);

        var expression = Assert.Single(context.Expressions.OfType<AlterSchemaExpression>());
        var sql = new Postgres15_0Generator(new PostgresQuoter(new PostgresOptions())).Generate(expression);
        Assert.Contains("owned_table", sql);
        Assert.Contains("old_schema", sql);
        Assert.Contains("new_schema", sql);
        var mysql = new MySql8Generator { CompatibilityMode = CompatibilityMode.STRICT };
        Assert.Throws<FluentMigrator.Exceptions.DatabaseOperationNotSupportedException>(() => mysql.Generate(expression));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AlterDefault_OwnedExpression_GeneratesProviderSql(bool postgres)
    {
        var connectionString = $"Data Source={Guid.NewGuid():N};Mode=Memory;Cache=Shared";
        var builder = Application.Configure([]).WithDatabase<DatabaseRegistrationTests.TestContext>(
            options => options.UseSqlite(connectionString),
            options =>
            {
                options.UseProvider(new SqliteMigrationProvider(), connectionString);
                options.AddMigration<OwnedAlterDefaultMigration>();
            });
        await using var app = await builder.BuildAsync();
        await using var scope = app.NativeApp.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var migration = services.GetRequiredService<IMigrationInformationLoader>().LoadMigrations().Values.Single().Migration;
        var context = new MigrationContext(services.GetRequiredService<FluentMigrator.IQuerySchema>(), services, connectionString);

        migration.GetUpExpressions(context);

        var expression = Assert.Single(context.Expressions.OfType<AlterDefaultConstraintExpression>());
        var sql = postgres
            ? new Postgres15_0Generator(new PostgresQuoter(new PostgresOptions())).Generate(expression)
            : new MySql8Generator().Generate(expression);
        Assert.Contains("alter_column_test", sql);
        Assert.Contains("name", sql);
        Assert.Contains("updated", sql);
    }
}
