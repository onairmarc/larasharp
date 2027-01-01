# Glossary

## Projects and repository layout

- **LaraSharp** (Laravel for C#) — a framework that brings familiar Laravel concepts to idiomatic C# and ASP.NET Core. The library and its namespaces use
  `LaraSharp`.
- **[LaraSharp.Generators](../../src/LaraSharp.Generators/README.md)** — emits service and model registries and checks for duplicate middleware during
  compilation.
- **[LaraSharp.Analyzers](../../src/LaraSharp.Analyzers/README.md)** — checks C# style independently of registry generation.
- **[LaraSharp.ExampleApp](../../src/LaraSharp.ExampleApp/README.md)** — the runnable host that exercises the framework from an application developer's
  perspective.
- **[LaraSharp.ExamplePackage](../../src/LaraSharp.ExamplePackage/README.md)** — a package that contributes services, routes, and migrations through a provider.
- **[LaraSharp.Tools](../../src/LaraSharp.Tools/README.md)** — a separate executable for GitHub issue, pull request, and release workflows.
- **[LaraSharp.Tests](../../tests/LaraSharp.Tests/)** — the framework test suite, including Roslyn diagnostics, generated code, and example integrations.
- **[LaraSharp.Tools.Tests](../../tests/LaraSharp.Tools.Tests/)** — the suite for GitHub workflows and tool behavior against local HTTP endpoints.
- **[Marketing site](../../site/README.md)** — the `site/` directory reserved for the public website. Developer documentation lives in `docs/`.

## Framework concepts

- **Service account** — an independent machine identity with its own roles and credentials.
- **Personal access token** — a named bearer credential owned by one user. Service accounts use the same token infrastructure with separate ownership.
- **Token ability** — a case-sensitive name that limits what a token can do. Permission checks also require a matching grant from the owner's roles.
- **RBAC** — role-based access control. Users and service accounts receive permissions exclusively through roles in a global or team scope. Keep `RBAC` uppercase
  in code.
- **Gate** — an authorization check for a named action, evaluated for the current or an explicitly selected user.
- **Resource policy** — a set of authorization actions for a model type or a specific instance.

- **Application builder** — the wrapper that configures a native ASP.NET Core application and registers route definitions.
- **Application** — the asynchronously disposable wrapper returned by `BuildAsync()`, exposing its root router and the native host.
- **Service provider** — an explicitly selected application or package class that registers services and boots before route mapping.
- **Framework database provider** — a scoped `IDatabaseProvider` implementation that performs provider-specific LaraSharp migration operations.
- **EF Core provider** — the EF implementation configured on a context that supplies database services and generates migration SQL; it must match the framework
  database provider when running LaraSharp migrations.
- **Route definition** — an application-owned implementation of `IRouteDefinition` that registers routes with a LaraSharp router during host build.
- **Definition prefix** — the explicit startup-only native route pattern passed to `WithRoutes<T>(prefix: "/api")`; it defaults to `""`, is not hot-reloaded, and
  implies no API middleware, statelessness, or authentication.
- **Controller marker** — `LaraSharp.Http.ControllerAttribute`, which opts a class into scoped concrete registration for minimal-API service injection, not MVC
  mapping.
- **Generated assembly registry** — an assembly attribute emitted by the generator that adds scoped service defaults when a route definition selects that
  assembly.
- **Model registry** — a generated collection of an assembly's model types, explicitly selected through `WithDatabase` for an EF context.
- **Migration** — an application- or package-owned named schema change registered explicitly; the LaraSharp base adapts schema operations to EF operations.
- **Migration registry** — an ordinally sorted snapshot of migration registrations; the host merges application and package registries.
- **Migration batch** — the pending migrations applied together by one explicit runner call, recorded in the shared LaraSharp history for reverse-order rollback.
- **Native EF migration set** — a separate group of EF migrations and its snapshot, not discovered by the LaraSharp runner.
- **Migration bundle** — an EF-generated executable for native EF migrations, separate from the LaraSharp runner.
- **Schema blueprint** — the table definition used by `Schema.Create` to collect columns and indexes as native EF operations.
- **Router** — a per-host wrapper that forwards route mapping to an ASP.NET Core endpoint builder.
- **Route group** — a native ASP.NET Core group sharing a path prefix and endpoint conventions with its member endpoints and nested groups. LaraSharp callback
  groups use that membership for inherited endpoint middleware.
- **Host constraint** — native endpoint metadata that restricts matching by host; it does not capture host labels or authorize tenants.
- **Endpoint filter** — a native ASP.NET Core handler filter that can inspect, wrap, or short-circuit endpoint execution.
- **Native builder** — the underlying `WebApplicationBuilder` exposed for host and service configuration.
- **Native host** — the `WebApplication` exposed by `Application.NativeApp`, where consumers can map native minimal endpoints outside LaraSharp route definitions.

## Process and tooling

- **Contribution gate** — the GitHub PR policy that checks the target branch and, except for exempt changes and trusted authors, an approved linked issue.
- **Claim marker** — a bot-authored comment prefix that records a PR's issue claim on the PR or issue so GitHub tooling can track and release it.
- **ADR** — architecture decision record. LaraSharp keeps decisions in [maintained documentation](./decisions/README.md) and prohibits new ADR files.
- **Roslyn** — the .NET compiler platform used by the analyzers and source generators.
- **GitHub Actions** — the automation service that runs [CI](../../.github/workflows/ci-framework.yml) and the repository's GitHub policy workflows.
- **NuGet** — the package manager used to restore dependencies and distribute the [LaraSharp package](../../src/LaraSharp/LaraSharp.csproj).
- **EF Core** — Entity Framework Core, the .NET library LaraSharp uses for data access and provider-specific migration operations.
- **xUnit** — the test framework used by `LaraSharp.Tests` and `LaraSharp.Tools.Tests`.
- **ASP.NET Core** — the .NET framework that owns hosting, routing, and request processing for the library's native application.
