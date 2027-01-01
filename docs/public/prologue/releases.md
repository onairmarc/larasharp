---
slug: /releases
---

# Release Notes

## LaraSharp 0.1.0

[LaraSharp 0.1.0](https://www.nuget.org/packages/LaraSharp/0.1.0) targets .NET 11. The NuGet package includes the framework, source generators, and analyzers.
Follow the [installation guide](../getting-started/installation.md) to create an ASP.NET Core application.

### Routing and Services

Organize endpoints in [route files](../basics/routing.md), apply middleware to groups, and register application or package services with
[service providers](../architecture/service-providers.md). LaraSharp generates scoped registrations for eligible middleware and marked controllers.

### Authentication and Authorization

Sign visitors in with [cookies](../security/authentication.md), issue [personal access tokens](../security/api-tokens.md), and control access to resources with
[permissions and policies](../security/authorization.md).

### Database Migrations

Applications and packages can share a [migration history](../database/migrations.md). The built-in migration runner supports MySQL. For SQLite, use Entity
Framework Core's own migration tools.
