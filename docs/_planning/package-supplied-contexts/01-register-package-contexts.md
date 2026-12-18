# Register package contexts

## Dependencies

**Blocked by:** none

**Blocks:** 02-ship-package-migrations.md, 03-audit-changes.md

## Context

An explicitly selected package registers its own EF Core context against the host database without weakening the single-host-context contract. This slice
delivers observable host-plus-package registration and isolated histories, including two contexts with identical migration IDs. Installing a package alone
does not select it, and startup does not run migrations. Use native EF and DI; no scanner, coordinator, custom migration engine, dependency graph, startup DDL,
or cross-context transaction.

**F1:** The existing `WithDatabase` rejects a second context and poisons provider registration; a distinct package registration preserves that host contract.
**F2:** A shared EF history treats an independent same-ID migration as applied; distinct histories allow both operations to run. The failure behavior section
records the proof and focused tests; the steps implement and verify both fixes.
Resolve F1 and F2 in this slice before running any migrations. Add a focused regression test for every new failure path.

Project rules: preserve native ASP.NET Core and EF behavior; use structured logging only at the existing owning boundary; propagate exceptions; protect shared
mutable state; use xUnit v3 theories for cases with the same setup and assertions; use named shared helpers in `Laravel.Tests/TestSupport/`; check the complete
resolved license tree before adding dependencies; fix build and test failures without suppressions. CI alone owns formatting; never run a formatter or style
linter. Update the documentation of the public registration contract in this slice. Do not create ADRs.

## Owned master-plan scope

- `## Fragility audit report`: F1, F2, and their registration failure contracts.
- `## Architecture` → `### Registration and database ownership`: registration and history contracts.
- `## Implementation steps` → `### Slice 1 — selected package contexts share the host database safely`: observable result, call-shape example, and steps 1–6,
  including the performance note and example.
- `## Configuration`, `## Tests`, and `## Documentation updates`: registration-specific clauses.

## Contracts

Add `ApplicationBuilder.WithPackageDatabaseConfiguration(Action<DbContextOptionsBuilder> configure)` and
`ApplicationBuilder.WithPackageDatabase<TContext>(string historyTable)` for a `DbContext`. The host calls `WithDatabase<THostContext>`, supplies a reusable
provider-and-connection callback, then selects package providers. A selected package provider calls `WithPackageDatabase` during `Register`. Reject a missing
host database or package database callback immediately with a message naming the missing operation. Both methods return the same builder. Reject a null
callback, a second package database configuration, and calls after build begins before changing builder or service state.

Do not replay the complete host `WithDatabase` callback: it may contain a host-only compiled model, seeder, or interceptor. The explicitly supplied package
database callback configures the same provider and connection as the host, without host-only settings. The host owns keeping these configurations aligned; show
reuse of one provider-and-connection callback in the example. Register package contexts with native `AddDbContext<TContext>` and invoke the package callback for
each package's options. Preserve the host's `WithDatabase` behavior, registry selection, model cache key, and exception behavior. Package contexts use their own
`OnModelCreating` and do not inherit the host's model registries. The package callback must configure exactly one relational provider. Preserve connection and
provider options while overriding the package's migrations assembly to `typeof(TContext).Assembly` and its history table to the supplied stable name. Use EF 9's
`RelationalOptionsExtension` clone methods and `IDbContextOptionsBuilderInfrastructure.AddOrUpdateExtension`; preserve the provider extension's runtime type.
Clear the callback's string migrations assembly, set history name and schema, and set the package assembly object **last**: EF gives the string precedence, and
its EF 9 relational options copy constructor does not copy the assembly object on subsequent clones. The explicitly named history table uses the provider's
default schema. Never transfer a callback's migrations assembly or history name into a package.

Validate a nonblank history table containing only ASCII letters, digits, and underscores, with at most 48 characters, leaving room under MySQL's 64-character
identifier limit; names must be unique under `OrdinalIgnoreCase`. Reserve the default `__EFMigrationsHistory` and compare with a configured host history name
after host options are materialized. Reject registration of the host context as a package, the same package context twice, an existing DI registration for the
same context or its options, or a history name conflicting with the host. Do not mutate the service collection on a rejected registration. Freeze package
registration when `BuildAsync` begins, and preserve independent state per `ApplicationBuilder`.

The explicit history name is an EF table identifier, not a connection string or a migration ID. Package authors must keep it stable across releases. Changing it
requires an explicit history migration outside this feature. Package providers may register unrelated services and routes as before. No new environment
variables, configuration keys, or CLI flags are introduced; `historyTable` is a required package argument.

```csharp
Action<DbContextOptionsBuilder> configureDatabase = options => options.UseSqlite(connectionString);
var builder = Application.Configure(args)
    .WithDatabase<ExampleDbContext>(configureDatabase, models => models.AddRegistry<Models>())
    .WithPackageDatabaseConfiguration(configureDatabase)
    .WithProvider<ExamplePackageServiceProvider>();

// In ExamplePackageServiceProvider.Register:
builder.WithPackageDatabase<ExamplePackageDbContext>("__EFMigrationsHistory_ExamplePackage");
```

The two package database methods are proposed; they do not exist yet. The package provider owns the fixed history name.

## Failure behavior

- **F1 — package context cannot use the existing registration path (high; confirmed).** `WithProvider<T>` calls a package's `Register` method.
  `ApplicationBuilder.WithDatabase<TContext>` rejects a second context whenever `_databaseRegistered` is set. Calling it for a package after the host's
  `WithDatabase` therefore throws and poisons provider registration; package registration through this API cannot coexist with the host. Native DI can register
  other contexts independently, but doesn't provide the planned package configuration and history contract. Add the distinct `WithPackageDatabase<TContext>`
  registration below without weakening `WithDatabase`'s existing single-host-context contract. Test the existing rejection and successful host-plus-package
  registration, duplicate package context, missing host database, and both provider selection orders specified below. Evidence:
  `Laravel/Foundation/ApplicationBuilder.cs:27-37,84-144`; existing provider failure tests are in `Laravel.Tests/Foundation/ServiceProviderTests.cs`.
- **F2 — shared EF history can hide an independent migration (high; confirmed).** EF 9.0.21 `Migrator.PopulateMigrations` compares migration IDs against all IDs
  returned by the configured history repository. Two contexts sharing a history table and the same ID cause the second context's migration to be treated as
  applied, even though its operation never ran. Use stable, explicitly named, distinct package history tables, verify them against the host and other selected
  package histories before exposing a context, and test two contexts with the same migration ID and different tables. Do not infer adoption from an existing
  history table. Evidence: EF Core 9.0.21 [`Migrator.PopulateMigrations`](https://github.com/dotnet/efcore/blob/v9.0.21/src/EFCore.Relational/Migrations/Internal/Migrator.cs).

Reject missing host setup or callback, duplicate context or history identity, invalid history name, non-relational or multiple providers, and conflicting package
registration with clear exceptions before package DDL. Registration errors propagate through `WithProvider` and poison the builder; EF invokes options callbacks
lazily, so callback errors propagate at context resolution instead. Do not add a second logging boundary. EF owns connections, transactions, DDL, and history;
do not promise transactional DDL rollback. Unsupported migration providers fail before package schema operations, although EF may already create history.

## Delivery constraints

Reproduce these verbatim — they bind the implementing agent:

- **Vertical slice.** This unit of work cuts through every layer it touches — schema, domain, service, transport, UI — and ends with that behavior wired up and
  observable. Nothing is left registered, injected, or created but uncalled, and wiring is never deferred to a later unit.
- **In place, on the current branch — unless it is main.** Before the first change, run `git rev-parse --abbrev-ref HEAD` to read the branch actually checked out;
  never assume from memory or from this document. If it is not the repository's main branch, work in place on it. If it is main, run
  `git checkout -b <descriptive-branch-name>` first and work on that new branch. Either way, do not switch to an existing branch, merge, or use a git worktree.
- **Repository-native verification.** Use the project's own test framework and runner command `dotnet test Laravel.Tests/Laravel.Tests.csproj` with its existing
  test directories, base classes, and factories. Run the suite scoped to the module (s) this unit touched — never the whole-repo suite; run each touched module's
  suite separately when the work spans several — and keep the runner's parallel flag. Do not write throwaway driver scripts, scratch runners, sandbox projects, or
  bespoke assertion helpers.

## Parallel execution

Use parallel agents within this sub-plan when work can be partitioned without overlapping edits. Assign clear ownership, coordinate shared files in the
current working tree, integrate and review their results, and run this sub-plan's verification before proceeding. Never run different sub-plans concurrently
or use worktrees.

## Plan-file deletion

Preserve this plan directory throughout your work. Do not delete, move, rename, stage for deletion, or restore a plan file or sub-plan file. Only the agent running
`plan-execute` may delete the consumed plan directory after every sub-plan succeeds and the repository's planning-lifecycle policy permits deletion.

## Steps

1. Check the current branch and main branch as required by delivery constraints. Read `Laravel/AGENTS.md`, repository policies, EF 9.0.21 relational options and DI
   implementation, and all callers of `WithDatabase`, `WithProvider`, and `BuildAsync`.
2. In `Laravel/Foundation/ApplicationBuilder.cs`, retain the host context type, explicit package database callback, and a typed resolver for the registered host's
   `DbContextOptions<THostContext>`; add `WithPackageDatabaseConfiguration(Action<DbContextOptionsBuilder>)` and
   `WithPackageDatabase<TContext>(string historyTable)` with the validation, lifetime, ordering, duplicate, and failure contracts above. Keep `WithDatabase`
   single-host semantics, existing registry behavior, and existing public API. Package registration must use native scoped EF DI.

   > ⚠ **Performance note:** `ModelRegistryCacheKeyFactory.Create` in `Laravel/Database/Internal/ModelRegistryExtension.cs` joins the already-frozen registry
   > names each time EF requests a model cache key. This occurs during model acquisition, not per query, and its impact is unmeasured. Compute the same identity
   > once after `ModelOptions.Freeze()` in `ApplicationBuilder.WithDatabase`, pass it to `ModelRegistryExtension`, and reuse it in the cache-key factory. Keep
   > calling the inner factory for every key and retain the empty-identity fallback and design-time dimension. Extend
   > `Laravel.Tests/ModelRegistryIntegrationTests.cs` to verify distinct registry sets, repeated contexts, and custom inner keys still produce the same
   > isolation behavior.

   Proposed changed portions, preserving the existing extension's other arguments:

   ```csharp
   var registries = modelOptions.Freeze();
   var registryIdentity = string.Join("|", registries.Select(type => type.AssemblyQualifiedName));
   // Pass registryIdentity when constructing each ModelRegistryExtension.

   // In ModelRegistryCacheKeyFactory.Create:
   var extension = context.GetService<IDbContextOptions>().FindExtension<ModelRegistryExtension>();
   return (inner.Factory.Create(context, designTime), extension?.RegistryIdentity ?? "");
   ```

3. In `Laravel/Database/Internal/PackageDatabaseOptions.cs`, apply the explicit package database callback to package options, validate one relational provider,
   clone that provider's relational extension with package context assembly, stable history name, and no history schema, and add it back via EF's options
   infrastructure. Clear the migrations assembly string and apply both history changes before setting the package assembly object last. Never mutate or reuse the
   host's options object. Test that the final concrete extension retains its package assembly after all changes and that no duplicate provider is added. Use the
   `AddDbContext` service-provider-aware options callback to resolve the existing host options and compare the materialized host history name before package DDL.
   Reject a missing or conflicting history without opening the database. Don't construct a second host context or invoke its callback separately. After the
   package callback, configure `RelationalEventId.PendingModelChangesWarning` to throw so Pomelo doesn't silently bypass the required drift check. Cover this
   behavior for both supported providers without changing host options.
4. In `Laravel.Tests/Database/PackageDatabaseRegistrationTests.cs`, use existing xUnit and host patterns to prove F1 and F2: select two distinct package contexts,
   preserve registration order and provider configuration, resolve each in a scope, and assert host/package model and options isolation. Configure two package
   contexts with the same EF migration ID but different table operations; apply both explicitly and assert each table and independent history. Test duplicates,
   blank/invalid/overlong names, host-history collision, missing host setup, provider-before-host, non-relational and multiple providers, null and duplicate
   package configuration, calls after build, callback errors, existing DI registrations, and no mutation after failed registration validation. Assert that options
   callback errors surface at context resolution and package DDL has not run.
5. Add real-provider tests for SQLite and MySQL. Reuse `Laravel.Tests/TestSupport/MySqlTestDatabase.cs`, which the proof extracted from
   `MySqlMigrationIntegrationTests.cs`. For MySQL use a unique database,
   verify the shared connection target and distinct EF histories, release connections, drop only the allocated database, and preserve both operation and cleanup
   exceptions. `LARAVEL_TEST_MYSQL` is required; missing or unreachable service fails, not skips.
6. Run focused database tests, `dotnet build Laravel.sln --no-restore`, and `dotnet test Laravel.Tests/Laravel.Tests.csproj` with a disposable MySQL 8 service and
   `LARAVEL_TEST_MYSQL` configured. Restore with `dotnet restore Laravel.sln` when needed. Fix failures without suppressions.
7. Update the registration portions of `README.md`, `Laravel/README.md`, `Laravel/AGENTS.md`, and `docs/standards/glossary.md` in this slice: public method
   contracts, provider order, explicit selection, host callback ownership, stable history names, failure boundaries, and no startup migrations.

## Verification

Use xUnit v3 and existing host and SQLite in-memory patterns, `MySqlTestServer`, and isolated `MySqlTestDatabase`. Run focused database and registry tests, then
`dotnet build Laravel.sln --no-restore` and `dotnet test Laravel.Tests/Laravel.Tests.csproj`. No scratch runner, bespoke harness, skipped tests, or new test
dependency. No Qlty baseline smell belongs to this slice.

## Documentation

Update the registration portions of `README.md`, `Laravel/README.md`, `Laravel/AGENTS.md`, and `docs/standards/glossary.md` with the contracts in Step 7.
Do not create ADRs or link durable documents to the plan.

## Acceptance Criteria

- F1 and F2 are remedied and all named success, rejection, and callback failure tests pass; no rejected registration mutates services.
- Distinct same-ID migrations create both tables and histories on the real providers; the host model and options remain isolated.
- Installing a package alone does not select it, and selecting it or starting the host does not automatically execute DDL.
- The registry identity optimization preserves inner factory keys, registry isolation, and design-time dimensions.
- The focused tests, required solution build, and full test project pass with disposable MySQL configured; documentation ships with the public API.
