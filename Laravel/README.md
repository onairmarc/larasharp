# Laravel library

The library provides Laravel-inspired application setup while retaining native ASP.NET Core hosting and routing.
Insert, update, delete, create, alter, rename, inspection, execution, and conditional migration stages are generated during the library build from its pinned
FluentMigrator references. Applications use the compiled stages; the packaged analyzer does not regenerate them. Shared generic column type and option contracts
and their adapters are generated too. The [generator guide](../Laravel.Generators/README.md) describes the baseline, diagnostics, and dependency-upgrade checks.

Migration convenience operations retain their own expression semantics. The migration adapter owns operation roots, expression collection, reversal, automatic
scripts, and failure context. Embedded scripts use the migration declaration's assembly and the shared expression collection; schema `Exists` queries execute when
called. Mutable index columns, column data types, and system methods retain their native conversion seams, and connection callbacks receive native arguments.

## Structure

| Component           | Source                             | Role                                                     |
|---------------------|------------------------------------|----------------------------------------------------------|
| Application builder | `Foundation/ApplicationBuilder.cs` | Configures the native host and registers routes          |
| Application options | `Foundation/ApplicationOptions.cs` | Defines typed native host startup settings               |
| Application         | `Application.cs`                   | Wraps the native host                                    |
| Service provider    | `Foundation/ServiceProvider.cs`    | Defines the explicit registration and boot contract      |
| Route definitions   | `Routing/RouteDefinitions.cs`      | Defines and registers route classes                      |
| Router              | `Routing/Router.cs`                | Forwards route mapping to the native endpoint builder    |
| Project             | `Laravel.csproj`                   | Declares the target framework and ASP.NET Core reference |

## Running and testing

### Database provider

`WithDatabase<TContext>` accepts a Laravel-owned migration configuration callback. The default SQLite setup reads
`ConnectionStrings:DefaultConnection`. To configure a separate SQLite migration connection, select the provider explicitly:

```csharp
builder.WithDatabase<AppContext>(
    options => options.UseSqlite(connectionString),
    configureMigrations: migrations =>
    {
        migrations.UseProvider(new SqliteMigrationProvider(), connectionString);
        migrations.AddMigration<CreateItems>();
    });
```

Import `Laravel.Database` and `Microsoft.EntityFrameworkCore`. Migration options are frozen after the callback. Automatic migration discovery is not implemented.
An EF provider callback without a migration provider does not register a migration runner.
The configured runner stores numeric FluentMigrator history in the `migrations` table. It does not adopt or backfill an existing `VersionInfo` table.
Register the database from a selected service provider's `Register` method. The registering provider's assembly is scanned for application migrations.
Use `ScanAssemblyContaining<T>()` or `AddMigration<T>()` when that convention is not the one you want.
to select individual declarations. The numeric version and class name must remain unchanged after release. Name the file `{version}_{ClassName}.cs`. Package migration registrations do not run
as application migrations. Run changes through `MigrationCoordinator`; resolving and calling the native runner directly bypasses its lease and identity checks.
Custom migration providers whose database driver does not expose SQLSTATE `23505` can register `IMigrationUniqueViolationDetector` to recognize their driver's
unique-constraint errors. Other database errors remain failures; a recognized conflict is accepted only when the stored identity matches.
Each migration provider must register an `IMigrationParameterSyntax` describing its driver's parameter names and SQL placeholders. The coordinator uses these
markers with bound parameters when reserving identities.

To convert an existing FluentMigrator setup, replace the native runner callback with `configureMigrations`, derive declarations from
`Laravel.Database.Migration`, give each a stable numeric version, and use `MigrationOperations` in `Up` and `Down`. The class name is the migration name. Select each declaration or its
assembly explicitly. The callback no longer accepts an `IMigrationRunnerBuilder`. FluentMigrator still executes migrations and manages numeric history; this is not
Laravel PHP migration history, and an existing `VersionInfo` table is not migrated.

An external adapter can implement the Laravel-owned `IMigrationProvider` contract while using native packages internally. This example uses SQLite to show the
registration shape; applications can use the built-in `SqliteMigrationProvider` instead:

```csharp
using FluentMigrator.Runner;
using Laravel.Database;
using Microsoft.Extensions.DependencyInjection;

public sealed class ExampleSqliteAdapter : IMigrationProvider
{
    public void Configure(IServiceCollection services, string connectionString)
    {
        services.AddFluentMigratorCore().ConfigureRunner(runner =>
            runner.AddSQLite().WithGlobalConnectionString(connectionString));
        services.AddSingleton<IMigrationParameterSyntax, SqliteParameters>();
    }
}

public sealed class SqliteParameters : IMigrationParameterSyntax
{
    public string ParameterName(int index) => $"p{index}";
    public string Placeholder(int index) => $"@p{index}";
}
```

An adapter must register exactly one matching native processor and generator, provide its database's parameter syntax, and handle unique violations when needed.
Only SQLite is live-tested here. Each adapter owner must verify supported operations, transaction guarantees, and integration against its own database. A native
runner resolved directly from DI bypasses coordinator safety.

Packages call `WithPackageMigrations()` from their provider's `Register` method. The registering provider identifies the package, and its assembly supplies the
migration types and source descriptors, which a source generator embeds. Use `WithPackageMigrations<TProvider>()` when an application registers a package outside
that provider's `Register` method. The default package ID is the assembly simple name in lowercase; use the original explicit ID if the assembly is renamed. An
application with several packages calls the method once per package provider. Publication calls `Register`, not `Boot`,
and does not build or start the host. Run `migrate:publish --package <package-id> --project <project-directory>`, then rebuild with the published files included
in the application migration assembly. Application and package migrations live in `Database/Migrations`. Publication writes each package migration to
`Database/Migrations/{timestamp}_{ClassName}.cs`, stamps the version to the current UTC time, and annotates the class with
`[PublishedMigration<T>]`. The published namespace is `{RootNamespace}.Database.Migrations`, using the project file name when `RootNamespace` is not set.
A selected published class replaces `T`. Package classes that are not replaced run directly. Migration classes must be public.
Projects with default compile items disabled must include them explicitly.

Publication skips a package migration when `Database/Migrations` already contains `[PublishedMigration<T>]` for that class.
Other outputs skip an existing file at the destination path. If it fails, the command writes "Migration publication failed. If files were created, inspect the reported paths for incomplete files before retrying." to standard error and returns exit code 1. That sentence is the command result, not an unhandled crash. Tests that expect this failure capture the sentence, so a passing `dotnet test` run does not print it. Inspect every reported created path and remove unwanted partial output manually before retrying; the command never
cleans up outputs. Review published `Down` methods against the deployed schema. Do not change the effects of an applied migration; add a new migration instead.

Use `[TimestampedMigration(2026, 12, 10, 8, 30)]` for a date-based version. An optional seconds argument follows the minute.
Derive from `AutoReversingMigration` to reverse the native expressions collected by `Up`. Not every expression supports reversal; an irreversible expression
causes rollback to fail. Derive from `ForwardOnlyMigration` when rollback must fail. Plan and document application-specific recovery before using it.
Add `[MigrationTags(MigrationTagBehavior.RequireAny, "blue", "green")]` to mark a migration, and call `migrations.SelectTags(true, "blue")`
to select a tag and include untagged migrations. With no selected tags, tagged migrations are excluded. Use `[MigrationTrait("category", "example")]`
to attach a named trait to native migration metadata.

Derive from `AutoScriptMigration` and embed scripts in the migration's assembly with names ending in
`Scripts.Up.{version}_{class}_{database}.sql` and `Scripts.Down.{version}_{class}_{database}.sql`. The runner tries the provider name and aliases, then `Generic`.
Missing or ambiguous resources fail the migration. Configured native auto-name conventions receive the original migration type and select the script names.

Register maintenance and profile classes with `AddMigration<T>()` or assembly scanning. Mark maintenance with
`[MigrationMaintenance(MigrationStage.BeforeAll)]` and profiles with `[MigrationProfile("demo")]`; call `migrations.SelectProfile("demo")` to run that profile.
Maintenance stages run through the native runner and do not add version history.

For example, a forward-only migration can create an audit table:

```csharp
[TimestampedMigration(2026, 12, 10, 8, 30)]
public sealed class CreateAudit : ForwardOnlyMigration
{
    public override void Up(MigrationOperations operations) =>
        operations.Create.Table("audit").WithColumn("id").AsInt64().PrimaryKey();
}
```

The coordinator retains identity reservations in `migration_identities`, including after rollback. On a conflict or interrupted migration, stop writers and runners,
back up the database, and compare the applied versions and reservations with the deployed declarations. Restore missing declarations and use a verified,
database-specific reconciliation procedure before retrying. Do not delete history or reservations to bypass a conflict.

Owned migrations can rename a table or column through `operations.Rename`. For example,
`operations.Rename.Table("old_items").To("items")` renames a table, and
`operations.Rename.Column("old_name").OnTable("items").To("name")` renames a column. `InSchema` selects a schema when supported by the
database provider. Provider support and errors come from FluentMigrator; SQLite and other databases do not necessarily support the same operations.
Renaming retains the table's data, but dropping a table in a rollback destroys its data. Back up data before destructive migrations or rollbacks.

Create a table with `operations.CreateTable("items").Id().String("name")`. `Id()` adds a `bigint` primary-key identity column named `id`. Call `StartingValue` when that identity should begin at a value other than the provider default. `String(name)` adds a required string of length 255; pass a length when it should differ, and call `Nullable()` when the column may be empty. The same identity column can be written as `operations.Create.Table("items").WithColumn("id").AsInt64().PrimaryKey().Identity()`. Chain `WithColumn` to add more
columns, and use column options such as `NotNullable()` and `WithDefaultValue("unknown")` where supported by the provider.
Add a column with `operations.Create.Column("name").OnTable("items").AsString(80).Nullable()`, or use
`operations.Alter.Table("items").AddColumn("name").AsString(80).Nullable()`. Changing an existing column with
`operations.Alter.Column("name").OnTable("items")` depends on provider support. Dropping a column in a rollback destroys its values.
The SQLite FluentMigrator provider doesn't support altering an existing column or adding a foreign key to an existing table. Those operations fail rather than
recording a successful migration.
On providers that support it, `SetExistingRowsTo(value)` on a new column supplies a value for existing rows. It is available on
`Create.Column` and `Alter.Table(...).AddColumn(...)` stages. FluentMigrator may emit an alter-column operation for this option, which SQLite does not support.
After an alter-table column's options, chain `AddColumn` or `AlterColumn` to queue another column operation.

Use `operations.Schema.Table("items").Exists()` and `operations.Schema.Table("items").Column("name").Exists()` to inspect the database.
Inspection runs while migration expressions are collected, before statements queued by that migration execute. Schema, sequence, index, and constraint
checks delegate to the configured provider and may not be supported by every database.

Use `operations.Insert.IntoTable("items").Row(new { id = 1, name = "example" })` to insert data,
`operations.Update.Table("items").Set(new { name = "new" }).Where(new { id = 1 })` to update it, and
`operations.Delete.FromTable("items").Row(new { id = 1 })` to delete it. `IfDatabase` selects expressions using native database names, aliases, or a predicate
while the migration collects expressions.

`operations.Execute.Sql`, `Script`, and `EmbeddedScript` queue SQL for native synchronous execution. Embedded scripts are found in the migration's assembly;
partial names must identify a single resource. The dictionary accepted by these methods replaces `$(name)` text in the script. This is text substitution,
not database parameter binding; never put application values into SQL through it. Use a parameterized command in `WithConnection` instead:

```csharp
operations.Execute.WithConnection((connection, transaction) =>
{
    using var command = connection.CreateCommand();
    command.Transaction = transaction;
    command.CommandText = "UPDATE items SET name = @name WHERE id = @id";
    var name = command.CreateParameter();
    name.ParameterName = "@name";
    name.Value = newName;
    command.Parameters.Add(name);
    var id = command.CreateParameter();
    id.ParameterName = "@id";
    id.Value = itemId;
    command.Parameters.Add(id);
    command.ExecuteNonQuery();
});
```

The callback runs synchronously when the queued operation executes, inside the coordinator lease and the provider's transaction when one is active. The runner owns
the connection and transaction; don't dispose or retain them after the callback. Parameter marker syntax depends on the database provider.

Use `operations.Delete.Table("items").IfExists()` to drop a table only when it exists. This permanently removes its data; recreating the table in `Down`
doesn't restore rows. Schema and sequence deletion depend on provider support.
Use `operations.Delete.Index("items_name_index").OnTable("items")` to remove a named index, or
`operations.Delete.Column("name").FromTable("items")` to remove a column. Removing a column destroys its stored values.
Delete named keys and constraints through `operations.Delete.ForeignKey("fk_items").OnTable("items")` and
`operations.Delete.UniqueConstraint("uq_items_name").FromTable("items")`. SQLite's FluentMigrator provider doesn't support deleting foreign keys or default
constraints; check the selected provider's capabilities before using these operations.
Create a named unique constraint with `operations.Create.UniqueConstraint("uq_items_name").OnTable("items").Column("name")`. SQLite's
FluentMigrator provider implements this operation as a unique index.
Create an index with `operations.Create.Index("items_name_index").OnTable("items").OnColumn("name").Ascending().WithOptions().Unique()`.
Index options and schema support depend on the selected provider. Dropping an index removes the index, not its table's rows.
For providers that support sequences, `operations.Create.Sequence("item_ids").StartWith(1).IncrementBy(1)` queues sequence creation. SQLite's
FluentMigrator provider doesn't support sequences.
`operations.Create.Schema("app")` creates a schema when supported by the migration provider. SQLite's FluentMigrator provider doesn't support schema creation.
For a provider that supports adding foreign keys, use
`operations.Create.ForeignKey("fk_items").FromTable("items").ForeignColumn("owner_id").ToTable("owners").PrimaryColumn("id")`.
The SQLite FluentMigrator provider doesn't support adding foreign keys as a separate operation.

### Service providers

Explicitly select application and package providers with `builder.WithProvider<TProvider>()`. Installing a package alone does not register it; automatic
discovery is not implemented. A provider derives from `Laravel.Foundation.ServiceProvider` and overrides `Register(ApplicationBuilder builder)` and optionally
`Boot(Application app)`. Registration runs immediately, sees configuration at that point, and may use `NativeBuilder.Services` without building another container.
Register packages first and application overrides afterward. Native DI selects the last single registration and preserves registration order for enumeration.
Package providers can call `builder.WithRoutes<T>()` during `Register` to contribute route definitions and their generated service registry.

Use `builder.AddSingleton<TService, TImplementation>()`, `AddScoped<TService, TImplementation>()`, and `AddTransient<TService, TImplementation>()`
for fluent service bindings. Use the single-type forms, such as `builder.AddSingleton<TService>()`, to register a concrete service as itself with any of the three
lifetimes. These methods retain native DI lifetime, validation, ordering, and disposal behavior. Use `NativeBuilder.Services` for other registrations, including
factories, instances, and keyed services.

After generated registries and native host build succeed, providers boot synchronously in selection order before route mapping. Nested selection retains call-entry
order. Boot may resolve singletons; create and dispose a scope for scoped services. Providers must not start the host during boot and own their external effects.
The builder owns provider instances but rejects disposable providers; native DI owns disposable services. Each builder is independent and must be used sequentially.
Duplicate provider selection and disposable provider types are rejected before construction. A constructor or registration failure poisons the builder; discard it
and retry with a fresh builder. Earlier side effects are not rolled back. Boot or route mapping failure disposes the host, preserving both failures if disposal fails.
Once build starts, the builder cannot build or select another provider.

### Application lifecycle

Use `await Application.RunAsync(args, configure)` to select web, `migrate`, `migrate:rollback`, or `migrate:publish` mode before creating a host.
Pass `new ApplicationOptions(args)` instead of `args` to set `ApplicationName`, `EnvironmentName`, `ContentRootPath`, and `WebRootPath` in every mode.
Options snapshot their arguments. In command mode, only arguments after the first application-level `--` reach the native host; earlier arguments belong to the
command. Explicit options determine the native host environment when they conflict with host arguments. Native application configuration can still contain the
argument value because command-line configuration is added again after host settings. The web root is applied separately after application configuration.

This is a source and binary breaking change: replace `await Application.Configure(args, configure).RunAsync()` or
`await Application.ConfigureCommands(args, configure).RunAsync()` with `await Application.RunAsync(args, configure)`. Public `CommandApplication` and its `Error`
property are removed. Startup returns an exit code; migration failures retain their existing logging. Publication failures report the stage and exception type without
the exception message, followed by the standard-error recovery message. `WithDatabase(..., migrateOnStartup: true)` opts the web host into startup migrations; the default
remains false.

Await `builder.BuildAsync()` to build the Laravel wrapper. This replaces `Build()` and is a source and binary breaking change. The wrapper
implements only `IAsyncDisposable`: replace `using` and `Dispose()` with `await using` and `DisposeAsync()`. This lets DI asynchronously
dispose services, including when provider boot or route mapping fails.

```csharp
using Laravel.Foundation;

var builder = Application.Configure(new ApplicationOptions(args) { ApplicationName = "MyApp" });
await using var app = await builder.BuildAsync();
var nativeApp = app.NativeApp;
```

`Args` contains the raw command line. Unset host settings use native defaults. `ApplicationName` controls native MVC application-part discovery when the entry
assembly differs from the application assembly; set it before registering MVC services.

Use `app.NativeApp` for native ASP.NET Core APIs. When calling `app.RunAsync()`, the native run loop owns disposal after it starts, including
when startup fails. If synchronous URL setup fails before the run loop starts, the caller owns disposal and must await `app.DisposeAsync()`.
When not running the application, the caller owns the wrapper as shown above. Build failures after host creation await host disposal; if
disposal also fails, an `AggregateException` contains the operation error first and disposal error second.

Route definitions receive a `Router` and map handlers with `Get`, `Post`, `Put`, `Patch`, `Delete`, `Options`, `Query`, `Match`, or `Any`. These methods
return `RouteHandlerBuilder`; `Group("/api")` returns `RouteGroupBuilder`. Use native `MapGroup`, `MapGet`, `WithName`, authorization conventions, and endpoint
filters on those builders. `Match` forwards its method list to `MapMethods`, and `Any` forwards to `Map`.

ASP.NET Core owns matching, method semantics, binding, service resolution, middleware, and request error reporting. `app.Routes` and unprefixed route definitions
share one root router. Use `routes.Prefix("/api").WithMiddleware<T>().Group(api => { ... })` to map member endpoints and nested groups with an inherited stack.
Use `WithRoutes<ApiRoutes>(prefix: "/api")` to mount one definition under a native group. The prefix defaults to `""`; direct DI registrations remain unprefixed.
It is explicit startup configuration, not hot-reloaded, and does not imply API middleware, statelessness, or authentication.
The callback executes synchronously. Group middleware runs only on selected member endpoints, not same-prefix nonmembers, 404s, or 405s. Migrate prefix-wide groups by
moving their endpoints inside the callback; configure native host middleware on `app.NativeApp` when it must run for other requests.

Endpoint middleware wraps the native request delegate and result execution. Declarations run outer group, inner group, then route, in registration order.
Group and route replacements run in that order and replace each matching type in place; a missing type adds nothing. Exclusions then remove every matching resulting
type, including route-local entries. Neither operation changes native host middleware. Native authorization can run before endpoint middleware; don't rely on endpoint
middleware to establish identity for native authorization. The `LARAVEL002` analyzer warns about repeated types within a fluent chain or consecutive calls on the
same local group or route variable. It cannot determine duplicates across arbitrary control flow or method calls.
Configure and map MVC independently;
the library does not alter its application model. Native endpoints, host constraints,
fallbacks, and `LinkGenerator` remain available without a Laravel-specific layer.

The framework package delivers a C# source generator as an analyzer. It emits an assembly registry for accessible concrete `IMiddleware` implementations and
classes marked `[Laravel.Http.Controller]`; both receive scoped concrete registrations. `BuildAsync()` invokes the registry once for each distinct assembly containing a
`WithRoutes<T>()` definition, before building the native host. This explicit assembly boundary avoids assembly graph scanning and process-wide state. An assembly
without a registry contributes nothing. An assembly without a selected route definition needs explicit registrations, as do conventional middleware and arbitrary
services. The marker supports minimal-API service binding; it does not configure MVC or prevent native MVC controller discovery.

Existing unkeyed concrete DI registrations win, including factories, instances, and other lifetimes. An interface-only or keyed registration does not replace
the unkeyed concrete default. Register constructor dependencies normally. Registry failures propagate before host creation; discard the builder after a failure,
because earlier registries may have changed its service collection. Native DI owns activation and reports missing dependencies.

This does not provide typed controller-expression routes, domain-label capture, or name prefixes. Use native handlers with request-scoped controller injection,
explicitly registered services, host constraints, endpoint filters, and host middleware. Host constraints do not authorize
tenants. Mapping failures dispose the host; if disposal also fails, both errors remain visible.

Use the build and test commands in the [root README](../README.md). The library is not a standalone application.

See [agent guidance](AGENTS.md) for the host boundary and implementation invariants.
