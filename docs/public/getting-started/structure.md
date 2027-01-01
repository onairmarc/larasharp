---
slug: /structure
---

# Directory Structure

- [The Root Directory](#the-root-directory)
- [The Routes Directory](#the-routes-directory)
- [The Http Directory](#the-http-directory)
- [The Providers Directory](#the-providers-directory)
- [The Models and Database Directories](#the-models-and-database-directories)

## The Root Directory

Open `Program.cs` to see how an application starts. If you're used to looking in `bootstrap/app.php` for route files or `bootstrap/providers.php` for
providers, you'll find both registrations here. `Bookshop.csproj` lists the project's dependencies, and `appsettings.json` holds its
[configuration](configuration.md).

Create directories as you need them. The [installation guide](installation.md) starts with just one new file: `Routes/Web.cs`.

## The Routes Directory

Define web routes in `Routes/Web.cs` and API routes in `Routes/Api.cs`. Register each class with `WithRoutes` in `Program.cs`.
The [routing guide](../basics/routing.md) shows how to give the API routes a common prefix.

## The Http Directory

Put [controllers](../basics/controllers.md) in `Http/Controllers` and [middleware](../basics/middleware.md) in `Http/Middleware`.
Match the namespace to the path. For example, `Http/Controllers/BookController.cs` belongs to `Bookshop.Http.Controllers`.

## The Providers Directory

Use `Providers` for [service providers](../architecture/service-providers.md). A provider gives you one place to register related services
and configure how your application uses them.

## The Models and Database Directories

Place a `Book` model in `Models/Book.cs`, your Entity Framework Core context in `Database`, and schema changes in
`Database/Migrations`. Register [migrations](../database/migrations.md) explicitly so LaraSharp knows which ones to run.
