# Example package

This project demonstrates a separate package that contributes a service and routes to an application. Select
`ExamplePackageServiceProvider` with `WithProvider<ExamplePackageServiceProvider>()`. Its `Register` method adds `PackageGreeting` to native
dependency injection and registers `PackageRoutes` under `/example-package`. The `/example-package/hello` route resolves that service.

Referencing the package alone does not register the provider or its route. See the [example app](../Laravel.ExampleApp/README.md) for a runnable host.

The provider registers its migrations with `WithPackageMigrations()`. The registering provider identifies the package and its assembly supplies the migrations, so no
type argument is needed inside the package. A source generator embeds each migration's C# source. An application selects a package provider with
`WithPackageMigrations<TProvider>()` when it registers migrations outside that provider.
Publication writes `Database/Migrations/{timestamp}_{ClassName}.cs` in the application's `Database.Migrations` namespace and annotates that class with
`[PublishedMigration<T>]`. Publish with `migrate:publish --package laravel.examplepackage --project <project-directory>`, rebuild, and select the application
assembly for migrations.
