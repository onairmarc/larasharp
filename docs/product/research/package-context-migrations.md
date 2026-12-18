# Package context migrations in .NET

Research date: December 16, 2026. Supplying a `DbContext` and owning its migration history are separate decisions. The examples below show distinct ecosystem
models, not one shared migration protocol.

## Established models

### EF Core: context and migrations can have different owners

EF Core supports migrations and the model snapshot in a separate project from the context. The host selects that assembly through the provider's
`MigrationsAssembly` option; design-time and runtime configuration must agree. The assembly can therefore belong to the application or be distributed with a
package. This assembly split alone does not schedule execution.
[Separate migrations project](https://learn.microsoft.com/en-us/ef/core/managing-schemas/migrations/projects)

EF tools scaffold for the active provider. Supporting several providers means maintaining a migration set for each provider and adding each model change to each
set. [Multiple providers](https://learn.microsoft.com/en-us/ef/core/managing-schemas/migrations/providers)

EF records applied migration IDs in `__EFMigrationsHistory` by default. `MigrationsHistoryTable` selects another name and schema; changing it after deployment
requires updating the existing history table. Separate histories are an available way to distinguish independent migration streams in the same database; they do
not resolve overlapping table ownership. [History table](https://learn.microsoft.com/en-us/ef/core/managing-schemas/migrations/history-table)

Execution is a separate choice: hosts can run EF tooling, deploy a migration bundle, apply reviewed SQL, or call `MigrateAsync` at startup. EF Core 9 and later
lock EF-driven migration execution; scripts run outside that lock. Microsoft favors bundles for automated deployments and scripts when SQL review is required.
Runtime migrations need schema permissions and can conflict with applications accessing the database during changes. Idempotent SQL support depends on the
provider; SQLite doesn't support it. Don't mix `EnsureCreated` with migrations.
[Applying migrations](https://learn.microsoft.com/en-us/ef/core/managing-schemas/migrations/applying)

### ABP: package-owned models, application-owned migration path by default

ABP modules have their own contexts and mappings, but its documented startup template combines module mappings into the application context and generates a
unified application migration path. Its separate `.DbMigrator` console application applies migrations and seeds data. ABP also documents separate databases and
adding each extra context to the migrator. Its authors cite provider-specific migrations and application mapping customization as reasons not to require each
reusable module to own its migration path.
[ABP migration guide](https://github.com/abpframework/abp/blob/rel-11.0/docs/en/framework/data/entity-framework-core/migrations.md)

### Orchard Core: module-owned, framework-executed version chains

Orchard Core's `DataMigration` is its own module migration mechanism, not EF Core migrations. A module supplies `Create` or `CreateAsync`, returning a version,
and `UpdateFromX` or `UpdateFromXAsync` methods follow the version returned by the previous step. Orchard runs these migrations automatically at application
start. Its documentation warns against changing existing version numbers because other tenants may still need the old chain. Its migrations can also change
content definitions, run recipes, and create indexes. [Orchard Core data migrations](https://docs.orchardcore.net/en/latest/docs/reference/modules/Migrations/)

### MassTransit: different choices for outbox and SQL transport

The EF outbox documentation adds MassTransit's inbox and outbox entities to the consuming context's model; this is a model integration example, not evidence
that the outbox ships an independently executed EF migration stream.
[EF outbox configuration](https://masstransit.io/configuration/middleware/outbox/#entity-framework)

Separately, MassTransit's SQL transport doesn't require EF. It offers an explicitly registered PostgreSQL or SQL Server migration hosted service, registered
before `AddMassTransit`, to create its database infrastructure. It supports an existing database and separate administrative credentials. This is a
transport-specific mechanism, not a general property of MassTransit's EF outbox.
[SQL transport migrations](https://masstransit.io/configuration/transports/sql/#configure-the-database-migrations)

## Decision points for package-supplied contexts

- **Migration author:** The host can generate and maintain migrations from package mappings, as in ABP's default approach, or the package can distribute migration
  sets alongside its context. The latter shifts provider coverage and upgrade-path maintenance to the package.
- **Execution owner:** Package-supplied migrations can still run in a host-controlled deployment step. Automatic startup execution is a separate choice, with the
  permissions and rollout tradeoffs in EF's guidance.
- **History and upgrades:** Choose the history location and ownership before deployment, retain a valid upgrade path for existing databases, and account for each
  supported provider. A separate history doesn't make conflicting schema changes safe.
- **Customization:** Host-owned generation accommodates host mapping changes; package-owned migrations need a defined contract for which schema and mapping
  customizations they support. These are design choices, not claims that EF or another framework supplies such a contract automatically.
