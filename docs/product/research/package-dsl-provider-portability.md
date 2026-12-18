# Package DSL migration portability

Research date: December 16, 2026. Scope: EF Core 9.0.21, Pomelo 9.0.0, and the current repository. This note reports source and existing test evidence;
it does not claim a new cross-provider implementation has been tested.

## Conclusion

One package-authored DSL sequence that produces native EF migration operations is feasible for a defined, tested intersection of SQLite and Pomelo MySQL
features. It is not implemented as a complete package migration system, and native operation objects alone do not guarantee equivalent behavior or remove EF's
need for historical target models. Provider-specific native operations and SQL remain an escape hatch, not a portability guarantee. The present documented
contract instead gives applications ownership of migration sets and snapshots and calls for separate sets when provider models differ.

The requested policy that the DSL is the only supported **package authoring** path can coexist with existing native **application** migrations. It must not be
confused with banning `Schema.NativeBuilder`: that property exposes the full EF builder inside a DSL migration, including raw SQL and provider extensions.
Nor should it imply existing application migrations are converted, replaced, or prohibited.

## Current implementation

- `Laravel/Database/Migrations/Migration.cs:7-18` subclasses EF `Migration`, seals the EF `Up` and `Down` overrides, and wraps their builder in `Schema`.
  Default `Down(Schema)` throws. EF still supplies the provider and owns execution.
- `Laravel/Database/Schemas/Schema.cs:5-43` exposes `NativeBuilder`, appends a `CreateTableOperation` and indexes, and delegates drop, rename, and table changes
  to EF. `Blueprint.cs:23-67` adds `int`, `long`, `DateTime`, and bounded strings; `Id()` adds a primary key and branches on the active provider.
  `TableBlueprint.cs:18-103` emits native column drops and renames, indexes, primary and unique constraints, and foreign keys. It doesn't expose an add-column
  wrapper. `SchemaExpression.cs` builds expression trees but has no migration execution path; see `Laravel/README.md:18-25`.
- `Blueprint.cs:7-11,39-49` writes SQLite `Sqlite:Autoincrement = true` or Pomelo `MySql:ValueGenerationStrategy = 1`, and rejects all other provider names
  for `Id()`. Pomelo's [enum](https://github.com/PomeloFoundation/Pomelo.EntityFrameworkCore.MySql/blob/9.0.0/src/EFCore.MySql/Metadata/MySqlValueGenerationStrategy.cs)
  assigns `IdentityColumn` the numeric value 1. The MySQL integration test proves this annotation works for its tested server, not that arbitrary annotations
  are portable. SQLite's generator consumes its autoincrement annotation while inlining a single-column primary key.
- `Laravel.Tests/Database/SchemaCreationTests.cs` and `SchemaTableTests.cs` verify operation shape, ordering, validation, and the native escape hatch.
  `ExampleMigrationIntegrationTests.cs:18-56` exercises mixed Laravel and native migrations, history, SQLite rebuilds, rollback, and row preservation.
  `MySqlMigrationIntegrationTests.cs:16-78,181-208` exercises a separate DSL migration on a real MySQL server and demonstrates partial DDL after failure.
  These tests do not run one identical authored migration sequence and historical models against both providers.
- The SQLite example uses `NativeBuilder.AddColumn` with explicit `INTEGER` in `Laravel.ExampleApp/Migrations/20261217011446_AddWidgetNote.cs:14-18`;
  the later native migration uses `TEXT`. Its designers and snapshot also contain SQLite `INTEGER` and `TEXT` types. They aren't evidence of a
  provider-independent model. The same example includes a package model, but the migrations themselves are application-owned.

## EF discovery, history, and models

EF's [9.0.21 migrations assembly](https://github.com/dotnet/efcore/blob/v9.0.21/src/EFCore.Relational/Migrations/Internal/MigrationsAssembly.cs) selects one
configured assembly, or the context's assembly by default. It discovers constructible EF migration subclasses with a `DbContextAttribute` matching the exact
context type and a `MigrationAttribute`, sorts IDs, and instantiates them with the active provider. A package assembly isn't automatically merged with an
application assembly. Selecting a separate assembly alone doesn't compose independent package and application migrations.

EF's [migration base](https://github.com/dotnet/efcore/blob/v9.0.21/src/EFCore.Relational/Migrations/Migration.cs) lazily builds operations using
`MigrationBuilder(ActiveProvider)` and builds `TargetModel` through `BuildTargetModel`; its default implementation is empty. The
[migrator](https://github.com/dotnet/efcore/blob/v9.0.21/src/EFCore.Relational/Migrations/Internal/Migrator.cs) supplies the current migration's finalized
target model for up SQL and the previous migration's target model for down SQL, or null when reverting to the initial database. It compares the selected snapshot
with the design-time model when validating pending model changes, and inserts or deletes history after generating migration commands. IDs and history ownership
therefore need explicit design; replaying operations without matching discovery, models, and history is not equivalent to EF migration execution.

SQLite's [9.0.21 generator](https://github.com/dotnet/efcore/blob/v9.0.21/src/EFCore.Sqlite.Core/Migrations/SqliteMigrationsSqlGenerator.cs) rewrites
constraint changes, drop and alter column operations into table rebuilds when the target relational model contains the table. It creates a temporary table from
that model, copies data, drops and renames tables, and recreates indexes; foreign-key PRAGMAs suppress transactions. An added foreign key can instead be folded
into a preceding create-table operation. If a required table is missing, the operation remains and unsupported generation can throw; the repository's
`MissingTargetTable_ThrowsAndDoesNotRecordMigration` test demonstrates this. Rebuild correctness requires the right historical schema, constraints, indexes,
column mappings, and provider annotations in both directions. `Down` on the first migration has no previous model, so it cannot assume one.

## Provider boundaries

The [EF relational SQL generator](https://github.com/dotnet/efcore/blob/v9.0.21/src/EFCore.Relational/Migrations/MigrationsSqlGenerator.cs) dispatches native
operations to provider generators and uses provider type mappings; some base operations throw without provider overrides. The
[Pomelo generator](https://github.com/PomeloFoundation/Pomelo.EntityFrameworkCore.MySql/blob/9.0.0/src/EFCore.MySql/Migrations/MySqlMigrationsSqlGenerator.cs)
filters operations, handles auto-increment keys, and varies rename-column and rename-index SQL by server capability. Older server paths require target-model
metadata. It rejects non-null schema properties unless configured with a schema translator, truncates generated index names, and gates sequences by server
version. SQLite ignores schema operations and rejects sequences. Thus names, types, constraints, collation, null and uniqueness semantics, server versions,
and data transformations need provider-specific verification even when the operation class is shared.

Native `MigrationBuilder` access and native operation and annotation access retain EF's full surface, including provider-specific extensions and SQL. Authors
must supply any needed provider branching, metadata, and reverse operations. A raw SQL or provider annotation escape cannot promise cross-provider semantics or
automatically update historical models. MySQL failure can leave schema changes without a history entry, as the integration test shows.

## Decisions and evidence still needed

1. Define the supported provider and server-version matrix and the exact portable DSL contract, including which unsupported operations fail early.
2. Choose how each migration obtains immutable, provider-correct historical target models and how the latest snapshot stays aligned with the runtime model
   without requiring developers to author separate provider migration sequences. Generated per-provider artifacts are distinct from separately authored sequences,
   but their generation, reproducibility, versioning, and distribution are not implemented or proved here.
3. Choose package context ownership, explicit discovery and composition, ordering, ID collision rules, history isolation, deployment, and upgrade behavior.
   Preserve native application discovery and migrations; separate histories don't resolve overlapping table ownership.
4. Prove one identical package-authored sequence on every supported provider: fresh install, multiple upgrades, rollback across rebuilds, retained data,
   metadata and annotations, repeat execution, model drift, native escape hatches, scripts or bundles, and failed DDL recovery. Current tests are narrower.
