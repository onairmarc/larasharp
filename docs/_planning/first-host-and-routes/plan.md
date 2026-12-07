# First host and routes — Implementation plan

## Goal

Deliver the first narrow slice of SP 11556: a runnable LaraSharp example with explicit ASP.NET Core bootstrap, explicit route
definitions, a configurable health route, native dependency injection and middleware, and integration tests. Keep the native
builder and application visible. LaraSharp is a provisional independent name and implies no Laravel endorsement.

## Fragility audit report

**Scope and evidence:** Change-scoped audit-only review of the proposed host lifecycle, route registration and mapping, example
HTTP pipeline, and test-host overrides. The repository has no application source, project files, or tests, so there are no
existing entry points or failure chains to trace. There are zero proved findings at every severity. This is an evidence limit,
not proof that the new design is failure-free. The .NET 10 integration-test documentation describes `WebApplicationFactory`,
test service replacement, and configuration timing; the Generic Host documentation describes host lifetime and shutdown.

**Coverage:** Host creation/build/run/disposal: skip, no implementation exists. Route registration and mapping: skip, no
implementation exists. Example request and test overrides: skip, no implementation exists. Rejected as unproved existing
findings: duplicate registration causing silent route duplication, lost test overrides, and host disposal leaks. Test these
as design requirements below; do not represent them as observed defects.

**Simplification and lenses:** Use native builder, host lifetime, endpoint mapping, and test host instead of a custom host,
router, lifecycle manager, or test harness. Outage-readiness: no operational code exists to assess; preserve native startup
errors and logs. Deletion-first: no existing code to delete; avoid speculative wrappers. Simplicity-first: one route convention
and explicit application bootstrap are the smallest proposed additions that satisfy this slice. No finding remediation order
applies. After implementation, the final fragility verification must inspect the actual introduced paths.

Sources: https://learn.microsoft.com/en-us/aspnet/core/test/integration-tests?view=aspnetcore-10.0 and
https://learn.microsoft.com/en-us/aspnet/core/fundamentals/host/generic-host?view=aspnetcore-10.0.

## Out of scope

Database, migrations, Blog CRUD, validation and error framework, authentication, app commands, CLI, templates, distribution,
publishing, frontend, custom router, configuration system, and Laravel feature parity. No claim of command-host compatibility
until a later slice proves it. No external services, Docker, Node, or public NuGet publishing.

## Affected components

| Component | Change | Responsibility |
| --- | --- | --- |
| Root build files | New | SDK pin, solution, centralized package versions, shared build settings, formatting, and ignores |
| `src/LaraSharp/` | New | Explicit route definition registration and native endpoint mapping |
| `examples/Blog/` | New | Runnable host, bootstrap, health endpoint, native routes, and DI example |
| `tests/LaraSharp.Tests/` | New | xUnit unit and HTTP integration tests |
| `README.md`, `docs/decisions/0001-native-host.md` | New | Usage and architectural rationale |

## Delivery constraints

Reproduce these verbatim — they bind the implementing agent:

- **Vertical slice.** This unit of work cuts through every layer it touches — schema, domain, service, transport, UI — and ends with that behavior wired up and
  observable. Nothing is left registered, injected, or created but uncalled, and wiring is never deferred to a later unit.
- **In place, on the current branch — unless it is main.** Before the first change, run `git rev-parse --abbrev-ref HEAD` to read the branch actually checked out; never
  assume from memory or from this document. If it is not the repository's main branch, work in place on it. If it is main, run `git checkout -b <descriptive-branch-name>`
  first and work on that new branch. Either way, do not switch to an existing branch, merge, or use a git worktree.
- **Repository-native verification.** Use the project's own test framework and runner command `dotnet test tests/LaraSharp.Tests/LaraSharp.Tests.csproj` with its
  existing test directories, base classes, and factories. Run the suite scoped to the module (s) this unit touched — never the whole-repo suite; run each touched
  module's suite separately when the work spans several — and keep the runner's parallel flag. Do not write throwaway driver scripts, scratch runners, sandbox projects,
  or bespoke assertion helpers.

Before branching, also run `git symbolic-ref --short refs/remotes/origin/HEAD`; if unavailable, identify main by checking `main`,
then `master`. Stop on a detached HEAD. This repository currently has no commits; if Git cannot create a branch from its
unborn main branch, stop and ask the user to establish the initial commit or authorize an alternate branch arrangement. Never
commit or discard the user's files without permission.

## Architecture

### Native application lifecycle

`examples/Blog/Program.cs` calls `WebApplication.CreateBuilder(args)`, invokes explicit application service registration,
builds once, configures middleware and endpoints, and runs the resulting `WebApplication`. Keep `Program` accessible to
`WebApplicationFactory<Program>`. Place registration and post-build configuration in `examples/Blog/Bootstrap/` as simple
static methods taking native builder or application objects. Do not create an independent host abstraction or temporary
service provider. Preserve native configuration sources, host options, middleware ordering, shutdown, and cancellation.
Do not read settings needed by test overrides before the native test host has applied them.

### Explicit route definitions

In `src/LaraSharp/Routing/IRouteDefinition.cs`, define `void Map(IEndpointRouteBuilder routes)`. In
`src/LaraSharp/Routing/RouteDefinitionExtensions.cs`, provide
`IServiceCollection AddRouteDefinition<T>(this IServiceCollection services) where T : class, IRouteDefinition`
and `IEndpointRouteBuilder MapRouteDefinitions(this IEndpointRouteBuilder routes)`.

Register each concrete definition explicitly as a singleton using an implementation-type service descriptor. At registration,
reject the same definition type twice with an `InvalidOperationException` naming the type; different definition types remain
allowed. Map registered definitions in registration order after build using the application's service provider. Do not scan
assemblies, construct another service provider, or claim to detect arbitrary duplicate HTTP routes. Let native routing own
endpoint matching, metadata, constraints, groups, filters, binding, and authorization.

The example's `Routes/ExampleRoutes.cs` maps `GET /api/example` in a native group, gives it a name, and resolves a scoped
`ExampleMessage` service via handler injection. Its response is JSON `{ \"message\": \"Hello from LaraSharp\" }` by default.
Add an explicit example middleware that sets `X-LaraSharp-Example: true` on responses before calling the next delegate.
This endpoint and middleware demonstrate interoperability, not production business behavior.

### Health endpoint

In `examples/Blog/Bootstrap/`, map `GET /up` using native endpoint APIs, returning HTTP 200 and plain text `OK`. The app
configuration key `Health:Path` overrides `/up`. Resolve it after build, require a nonempty path starting with `/` and
without query or fragment, and fail startup with a clear `InvalidOperationException` for invalid values. Map once at startup;
changes need a restart. Do not claim readiness or dependency checks.

## Implementation steps

### Slice 1 — Start and test the native application

Observable result: a developer runs the example, receives health and example responses, and runs isolated tests through the
native test server.

1. Perform the branch checks above. Inspect untracked files and preserve them. Confirm restore of the pinned direct packages
   before committing to their compatibility; stop and report a restore or version conflict instead of silently changing pins.
2. Create `LaraSharp.sln`, `global.json` with SDK `10.0.404`, `Directory.Build.props`, `Directory.Packages.props`,
   `.editorconfig`, and `.gitignore`. Target `net10.0`, C# 14, nullable enabled, implicit usings, and built-in analyzers.
   Pin direct test dependencies centrally: `Microsoft.AspNetCore.Mvc.Testing` 10.0.15, `xunit` 2.9.3,
   `xunit.runner.visualstudio` 3.1.5, and `Microsoft.NET.Test.Sdk` 18.0.1. Use the ASP.NET Core shared framework for
   the runtime library; runtime must not reference the example or test tooling. Ignore build output and local IDE files,
   without deleting the existing `.idea/` directory.
3. Implement the route interface and extensions exactly as described. Reject duplicate type registrations before adding a
   second descriptor; leave the first intact. Do not catch mapping or DI exceptions and report false startup success.
4. Implement `examples/Blog/Blog.csproj`, `Program.cs`, explicit bootstrap methods, `Routes/ExampleRoutes.cs`, and the
   scoped example service. Register and map the definition exactly once. Preserve native configuration and middleware order.
   Validate and map the health path after build. Run through native host lifetime; do not start a second host.
5. Add `tests/LaraSharp.Tests/LaraSharp.Tests.csproj` and xUnit tests. Use native `WebApplicationFactory` and `HttpClient`,
   not custom test helpers. Test all scenarios in the Tests section. Dispose clients, factories, scopes, and hosts. Verify
   that a failed duplicate registration does not mutate the original registration and that invalid health settings stop
   startup rather than mapping a fallback endpoint.
6. Write the README and ADR described below. Verify a clean `dotnet restore LaraSharp.sln`,
   `dotnet build LaraSharp.sln --no-restore`, `dotnet test tests/LaraSharp.Tests/LaraSharp.Tests.csproj`, and
   `dotnet format LaraSharp.sln --verify-no-changes`. Run the example with
   `dotnet run --project examples/Blog/Blog.csproj`, request `/up` and `/api/example`, then stop it gracefully.
   Record results and any platform limitations honestly. Fix failures; do not disable analyzers or skip tests.

### Final engineering gates

1. After the slice and its tests pass, load `change-audit` with the `skill` tool. Audit all branch changes for materially
   useful simplifications, implement accepted fixes, and rerun all tests and formatting checks.
2. Load `fragility-audit` with the `skill` tool and run its `--verify-changes` mode over the new host, routes, middleware,
   and test-host call paths. Remediate every eligible proved finding in this execution, run focused tests, and re-verify until
   clean; do not create another plan. Then rerun the slice test command.
3. After every sub-plan succeeds and durable documentation lands, only the agent running `plan-execute` may delete
   `docs/_planning/first-host-and-routes/`; preserve it until then. Obtain deletion consent if required by active file rules.

## Configuration

- `Health:Path`: application configuration string; default `/up`; valid nonempty absolute path beginning with `/`, with no
  query or fragment; read at startup after build and not hot-reloaded. It permits applications to choose their health path.
  Invalid input stops startup with a clear error.
- `Example:Message`: example application configuration string, default `Hello from LaraSharp`; read by the scoped service
  when serving a request through injected `IConfiguration`. It demonstrates native configuration and test overrides, not a
  framework setting. Do not store secrets.
- SDK and package pins are build settings, not application configuration. Preserve the native configuration provider order.

## Migration

No database or data migration.

## Tests

The repository has no existing test tooling; SP 11556 explicitly asks for xUnit and integration tests. Create the test project
at `tests/LaraSharp.Tests/` using xUnit and `Microsoft.AspNetCore.Mvc.Testing`. Run
`dotnet test tests/LaraSharp.Tests/LaraSharp.Tests.csproj`. No existing base class, fixture, or factory exists.

- **Route registration:** one and multiple definitions map in registration order; duplicate type throws and leaves the
  original descriptor unchanged; distinct types work; native group, route name, metadata, and DI handler work.
- **HTTP:** `/up` returns 200 and `OK`; configured health path works and the default returns 404 when replaced; invalid
  paths fail startup. `/api/example` returns the expected JSON and the middleware header.
- **Overrides and isolation:** `WebApplicationFactory` changes `Example:Message` using native configuration and replaces
  the scoped service using native test service registration; assert changed responses and independent factory instances.
  Dispose all factories and clients.
- **Lifetime and failures:** exercise startup and `StopAsync` with a cancellation token, assert lifecycle notifications and
  disposal of a resolved disposable scoped service; verify canceled work propagates rather than returning a false success.
  Assert a definition whose mapping throws causes startup to fail with the original error.
- **Native configuration:** assert the app receives the intended command-line arguments and that environment-specific
  configuration and test overrides remain available through the native builder.

Qlty is unavailable because `.qlty/qlty.toml` is absent; no Qlty scan is included.

## Documentation updates

- `README.md`: independent project status, prerequisites, restore/build/test/run commands, endpoint responses, config,
  bootstrap and route examples, native interoperability, limitations, and a short comparison with stock Minimal APIs.
- `docs/decisions/0001-native-host.md`: compare native explicit bootstrap with a custom host and router; record the native
  choice, tradeoffs, and unproven future command-host integration.
- No project-specific standards or existing documentation were found. Follow the global agent instructions, including
  roughly 165-character Markdown line wrapping. Do not claim Laravel endorsement.

## Plan validation

**Status:** Validated by feature-planning; workflow lenses and planning review are complete.

## Plan lifecycle

This plan is throwaway scaffolding, not durable documentation. Preserve the entire plan directory until every sub-plan
succeeds; do not delete, move, rename, stage for deletion, or restore plan files. Only the agent running `plan-execute`
may delete the consumed directory after every sub-plan succeeds and applicable deletion rules permit it.
