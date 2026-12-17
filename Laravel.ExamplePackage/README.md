# Example package

This project demonstrates a separate package that contributes a service and routes to an application. Select `ExamplePackageServiceProvider` with
`WithProvider<ExamplePackageServiceProvider>()`. Its `Register` method adds `PackageGreeting` to native dependency injection and registers `PackageRoutes` under
`/example-package`. The `/example-package/hello` route resolves that service.

Referencing the package alone does not register the provider or its route. See the [example app](../Laravel.ExampleApp/README.md) for a runnable host. Package
models also require explicit selection of the package's generated model registry in the application's `WithDatabase` configuration. Use the same selection for
runtime and EF design-time tooling; selecting the service provider alone does not select models. The application owns migration sets and snapshots, including
package models, and needs separate sets where provider models differ. Keep generated target models for SQLite rebuilds. If DDL fails, inspect schema and EF
history before recovery rather than assuming rollback. See the [example tooling guide](../Laravel.ExampleApp/README.md#ef-migration-tooling) for EF commands and
native bundles.
