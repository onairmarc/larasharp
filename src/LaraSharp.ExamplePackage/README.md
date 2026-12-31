# Example package

This project demonstrates a separate package that contributes a service and routes to an application. Import `LaraSharp.ExamplePackage.Providers` and select the
provider with `WithProvider<ExamplePackageServiceProvider>()`. Its `Register` method adds `PackageGreeting` to native dependency injection, registers
`PackageRoutes` under `/example-package`, and calls `WithMigrations(CreatePackageNotes.Registration)`. Each package migration defines its stable name and
factory in its `Registration` property. The `/example-package/hello` route resolves that service.

In a host using `WithAuthentication()`, selecting the package routes also selects the generated [PackageNotePolicy](Policies/PackageNotePolicy.cs). A verified user
can view a nonblank note. Check `await gate.AllowsAsync(Ability.View, note)` through `IGate<User>`. The host can override the mapping with `AddPolicy`.

Referencing the package alone does not register the provider, its route, or migrations. See the [example app](../LaraSharp.ExampleApp/README.md) for a runnable
host. Package models also require explicit selection of the package's generated model registry in the application's `WithDatabase` configuration. Use the same
selection for runtime and EF design-time tooling; selecting the service provider alone does not select models. Package and application migration names share the
runner's history and batches. The built-in database provider supports MySQL; consumers can replace it with an implementation matching their EF provider. The
caller invokes the scoped runner explicitly or opts in to startup migrations. Rollback reverses the latest batch. MySQL can commit partial DDL, so inspect
schema and LaraSharp history before retrying. Native SQLite and EF migration behavior outside the runner remains available. The example app owns and registers
its separate migration linking widgets to package notes.
