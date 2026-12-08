# Generated service registration — implementation plan

## Goal

Automatically register application middleware and Laravel controllers as scoped DI services before the native host is built. A consuming project's incremental
generator emits an assembly registry during compilation; `ApplicationBuilder.Build()` invokes registries belonging to the assemblies of its `WithRoutes<T>()`
definitions. The example app removes both manual registrations, while native routing, dependency injection, middleware activation, and MVC remain in control.

## Fragility audit report

**Executive summary:** The change-scoped audit covered the builder, route registration and mapping, the example's middleware and handler, native service
activation, and independent test hosts. Two high-severity acceptance blockers were proved. Generator and registry code does not exist yet; its failures are
target-flow contracts, not claims about current behavior. The audit used ASP.NET Core 11 official documentation where framework source was unavailable locally.

### Validated findings

- **F1 — Middleware requires manual DI registration.** `Laravel.ExampleApp/Program.cs` registers `ExampleMiddleware`, then adds it via
  `Application.Routes.Group().Middleware<T>()`; `Laravel/Application.cs` forwards that type to `UseMiddleware<T>()`. The type implements `IMiddleware`, whose
  native factory resolves it from DI for each request. `ApplicationGroup_UnregisteredMiddleware_PropagatesNativeFailure` in
  `Laravel.Tests/RouteMiddlewareTests.cs` proves the matching request throws when an implementation is unregistered. Removing the example's registration
  without replacement blocks the requested behavior. Register generated scoped defaults before host build and prove the example responses include the header.
  Preserve the existing genuinely unregistered middleware test and native missing-dependency failure.
- **F2 — Handler service inference requires controller registration.** `Laravel.ExampleApp/Routes/Api.cs` takes `UsersController` as a handler parameter;
  `Laravel.ExampleApp/Program.cs` explicitly registers it before `ApplicationBuilder.Build()`. Native minimal-API service inference relies on registration;
  without it, the requested removal cannot guarantee the handler works. The exact native failure timing without registration is not established. Mark the
  example controller and register its concrete type before native build and route mapping; assert `/api/users/42` succeeds without the manual registration.
  See the [ASP.NET Core 11 parameter binding documentation](https://learn.microsoft.com/en-us/aspnet/core/fundamentals/minimal-apis/parameter-binding?view=aspnetcore-11.0)
  and [middleware activation documentation](https://learn.microsoft.com/en-us/aspnet/core/fundamentals/middleware/extensibility?view=aspnetcore-11.0).

### Simplification and coverage

One registry per participating assembly and one invocation per builder avoid process-global state, type scanning, route-call syntax analysis, and custom
middleware or controller activation. Deleting manual registration without replacing it cannot meet F1 or F2. Explicit DI registrations remain authoritative.
The audit reviewed route duplicate detection, mapping order, separate hosts, request failures, and host disposal. No other eligible current failure was proved.
Missing or malformed future registries and generator packaging were rejected as current findings, but their target behavior is specified below. Outage-readiness:
propagate errors without duplicate logging; deletion-first: native DI remains the sole activation owner; simplicity-first: no reflection-based type scan,
service locator, retries, or new configuration. Remediate F1 and F2 together in Slice 1.

## Out of scope

- Automatic registration of arbitrary services, conventional middleware that does not implement `IMiddleware`, or controller action discovery and invocation.
- Automatic assembly graph scanning, process-entry-assembly assumptions, and registration of middleware-only libraries without a `WithRoutes<T>()` type.
- Replacing native MVC discovery, changing middleware ordering or path matching, adding database migrations, or introducing a second DI container.
- A new user-facing assembly selection API, lifetime configuration, or an opt-out mechanism.

## Affected components

| Component | Change | Outcome |
| --- | --- | --- |
| `Laravel/Application.cs`, `Laravel/Routing/RouteDefinitions.cs` | Modify | Track successfully registered route assemblies and invoke registries before native build. |
| `Laravel/` registration contract | New | Provide a Laravel controller marker and assembly registry attribute contract. |
| `Laravel.Generators/` | New | Produce a registry for eligible types in each consuming compilation. |
| `Laravel.sln`, `Laravel/Laravel.csproj`, `Laravel.ExampleApp/Laravel.ExampleApp.csproj` | Modify | Build and distribute the generator as an analyzer; attach it to the example. |
| `Laravel.ExampleApp/` | Modify | Mark the controller and remove manual middleware and controller registrations. |
| `Laravel.Tests/` | Modify | Prove generated registration, native DI, assembly scope, error behavior, and independent hosts with xUnit and TestHost. |
| `README.md`, `Laravel/README.md`, `Laravel/AGENTS.md`, `Laravel.ExampleApp/README.md`, `docs/standards/glossary.md` | Modify | Document the contract and its limits. |

## Delivery constraints

Reproduce these verbatim — they bind the implementing agent:

- **Vertical slice.** This unit of work cuts through every layer it touches — schema, domain, service, transport, UI — and ends with that behavior wired up and
  observable. Nothing is left registered, injected, or created but uncalled, and wiring is never deferred to a later unit.
- **In place, on the current branch — unless it is main.** Before the first change, run `git rev-parse --abbrev-ref HEAD` to read the branch actually checked out; never
  assume from memory or from this document. If it is not the repository's main branch, work in place on it. If it is main, run `git checkout -b <descriptive-branch-name>`
  first and work on that new branch. Either way, do not switch to an existing branch, merge, or use a git worktree.
- **Repository-native verification.** Use the project's own test framework and runner command (`dotnet test Laravel.Tests/Laravel.Tests.csproj`) with its existing
  test directories, base classes, and factories. Run the suite scoped to the module (s) this unit touched — never the whole-repo suite; run each touched module's
  suite separately when the work spans several — and keep the runner's parallel flag. Do not write throwaway driver scripts, scratch runners, sandbox projects,
  or bespoke assertion helpers.

Determine main using `git symbolic-ref --short refs/remotes/origin/HEAD`, falling back to `main`, then `master`; stop on detached HEAD. The repository requires
`dotnet build Laravel.sln --no-restore` and `dotnet test Laravel.Tests/Laravel.Tests.csproj`. Do not run formatters or suppress diagnostics.

## Architecture

### Registration ownership and assembly selection

Add `Laravel/ControllerAttribute.cs` defining `Laravel.ControllerAttribute`, a class-only, non-inherited marker. It means scoped registration for minimal-API
handler injection; it does not add MVC services, map MVC actions, or change native MVC discovery. Use `[Laravel.Controller]` in the example to avoid ambiguity
with `Microsoft.AspNetCore.Mvc.ControllerAttribute`. A public class whose name ends in `Controller` may independently be discovered by native MVC.

Add `Laravel/GeneratedServiceRegistryAttribute.cs`: an abstract, assembly-targeted, non-inherited attribute with `AllowMultiple = false` and
`public abstract void Register(IServiceCollection services)`. For each consuming compilation the generator emits one internal sealed derived attribute and
an assembly-level use of it. Its `Register` directly invokes
`Microsoft.Extensions.DependencyInjection.Extensions.ServiceCollectionDescriptorExtensions.TryAddScoped<T>(services)` for every eligible concrete type.
No emitted code reads route bodies or discovers controller usages. Use semantic symbols, not suffix or syntax-string matching, and deduplicate partial
declarations. `TryAddScoped<T>` preserves an existing unkeyed registration of the concrete type, including factory, instance, or another lifetime; registrations
under only an interface or a keyed registration are distinct and do not replace that concrete unkeyed default.

`ApplicationBuilder` records `typeof(T).Assembly` only after `AddRouteDefinition<T>()` succeeds. In `Build()`, inspect those assemblies in first route
registration order, deduplicated by assembly identity, and invoke each generated `GeneratedServiceRegistryAttribute.Register(NativeBuilder.Services)` exactly
once for that build before `NativeBuilder.Build()`. There is no process-wide cache or mutable static registry. An assembly without the attribute contributes
nothing; this preserves native-only assemblies and hosts with no route definitions. A middleware-only or controller-only assembly without a registered route
definition is outside discovery scope and its services require explicit DI. This is an intentional limitation, not assembly graph scanning.

`WithRoutes<T>()` remains duplicate-rejecting, definitions remain singleton and map in registration order, and mapping failures still dispose the built host
and preserve simultaneous disposal errors. Native middleware activation and handler binding remain unchanged.

### Generator contract and delivery

Create `Laravel.Generators/Laravel.Generators.csproj` targeting `netstandard2.0` and `Laravel.Generators/ServiceRegistryGenerator.cs` with
`IIncrementalGenerator`. Use the centrally pinned `Microsoft.CodeAnalysis.CSharp` 5.9.0 in `Directory.Packages.props` with private analyzer dependencies;
its [NuGet metadata](https://api.nuget.org/v3-flatcontainer/microsoft.codeanalysis.csharp/5.9.0/microsoft.codeanalysis.csharp.nuspec) lists a .NET Standard 2.0
asset and the MIT license. Review the resolved transitive tree under `docs/standards/policies/dependency-licensing.md`.
Add the project to `Laravel.sln`. Reference it as an analyzer with `OutputItemType="Analyzer"` and `ReferenceOutputAssembly="false"` in
`Laravel.ExampleApp/Laravel.ExampleApp.csproj`. Add a build-only project reference from `Laravel/Laravel.csproj` so the generator builds before packing, and include
its output under `analyzers/dotnet/cs` in the framework's NuGet package. Do not add it as a runtime dependency. Confirm the package's analyzer entry using the
project's normal .NET packaging tooling. The installed SDK's C# compiler reports version 5.12.0, which can load the pinned 5.9.0 Roslyn API.

Discover declarations in the current compilation only. Register non-abstract, non-static, non-open-generic classes implementing
`Microsoft.AspNetCore.Http.IMiddleware` and non-abstract, non-static, non-open-generic classes carrying `Laravel.ControllerAttribute`. Types must be accessible
from generated assembly-level code; include internal and accessible nested types. For a marked controller or an `IMiddleware` implementation that is concrete
but inaccessible or open generic, emit a compile-time error identifying the type and reason rather than generating invalid code or silently dropping it.
Abstract types are intentionally ignored. One type qualifying by both mechanisms gets one registration. Emit deterministic fully qualified names in ordinal
order and a registry even when the eligible set is empty.

### Failure behavior

The generator reports unsupported candidates and compiler errors at build time. Registry-attribute discovery or registry invocation errors propagate from
`ApplicationBuilder.Build()` before a native host is created; never catch and continue or log them twice. A missing registry attribute is the intentional
native-only case, not a registry error. If a registry invocation fails after another registry has added services, the builder's service collection may contain
partial additions; do not build a host or retry automatically, and require the caller to discard that builder and correct the cause. Existing mapping cleanup
continues to apply after host creation. Constructor dependencies, missing services, middleware exceptions, and request errors remain native failures; never
silently create a controller or fall back to another lifetime.

## Implementation steps

### Slice 1 — Generated defaults serve requests

Observable outcome: without the two example registrations, `/api/hello` and `/api/users/42` execute through native DI and the example middleware.

1. Trace the current `WithRoutes<T>()`, `AddRouteDefinition<T>()`, `Build()`, route mapping, `UseMiddleware<T>()`, example handler, and affected callers and tests.
   Confirm the repository's actual ASP.NET Core and Roslyn contracts before changing them. Keep native MVC and the existing mapping/disposal boundary intact.
2. Add the controller marker and registry attribute contracts under `Laravel/` as specified above. Apply `[Laravel.Controller]` to
   `Laravel.ExampleApp/Controllers/UsersController.cs`.
3. Add the incremental generator and its analyzer project, source discovery, diagnostics, deterministic generated registry, solution wiring, consuming-project
   analyzer reference, and framework package analyzer asset as specified above. Review and record licenses for the resolved dependency tree. Do not restore the
   removed route-syntax-based controller catalog.
4. Update `Laravel/Application.cs` to record route assemblies only after successful `WithRoutes<T>()`, and invoke each assembly's registry once per build before
   native host construction. Preserve registration order, explicit DI, independent builders, and the failure boundaries described above.
5. Remove only the two manual registrations from `Laravel.ExampleApp/Program.cs` and `Laravel.Tests/ExampleAppTests.cs`; retain the middleware pipeline call and
   all native routes. Update tests and durable documentation listed below. Preserve the unregistered middleware test by leaving its builder without selected
   route assemblies, and retain failure, middleware ordering, and MVC coverage.
6. Add the tests below in the existing `Laravel.Tests/` project, including generator diagnostics and registry invocation failures. Run
   `dotnet test Laravel.Tests/Laravel.Tests.csproj` and `dotnet build Laravel.sln --no-restore`. The initial `qlty smells --all` baseline had no findings; do not
   add smells in changed production code. Run the following affected-path scan; the installed Qlty CLI rejects `--all` combined with paths:

   ```sh
   qlty smells Laravel/Application.cs Laravel/ControllerAttribute.cs Laravel/GeneratedServiceRegistryAttribute.cs \
     Laravel.Generators/ServiceRegistryGenerator.cs Laravel.ExampleApp/Program.cs Laravel.ExampleApp/Controllers/UsersController.cs
   ```

### Final engineering gates

7. Load `change-audit` with the `skill` tool. Audit every branch-changed file for data-structure, state-representation, and control-flow simplifications, accounting
   for each with a fix or evidence-backed skip. Trace and implement accepted changes; run the affected tests and required build until they pass.
8. Load `fragility-audit` with the `skill` tool and run `--verify-changes` mode over every changed file and directly affected call path. Apply the change-scoped
   relevance gate. Remediate each accepted finding here, add focused failure-path tests, run affected tests, and re-verify until no eligible proved finding
   remains. Do not create another plan. Run `dotnet build Laravel.sln --no-restore` and `qlty smells --all`; compare with the empty baseline and fix new
   changed-code smells. Stop for a user decision if a remediation cannot proceed without one.
9. After every sub-plan succeeds, the agent running `plan-execute` removes `docs/_planning/generated-service-registration/` and its index entry in the same
   change, following `docs/_planning/README.md` and file-deletion confirmation rules. Coding sub-agents preserve all plan files.

## Configuration

No new runtime configuration keys. The generator is delivered as a compiler analyzer; consuming source-project references explicitly attach the analyzer, while
the framework package supplies its analyzer asset. The registry scope is fixed to assemblies of registered route definitions.

## Migration

No database or data migration. Existing explicit DI registrations remain valid and win over generated defaults. Existing route assemblies without a generator
continue to work with their explicit registrations. Removing the example registrations is part of Slice 1.

## Tests

Use xUnit v3 and `Microsoft.AspNetCore.TestHost` in `Laravel.Tests/`; run `dotnet test Laravel.Tests/Laravel.Tests.csproj`. Use the existing application and
route test patterns rather than a scratch project. Add `Microsoft.CodeAnalysis.CSharp` to the test project using the centrally pinned version and a normal
reference to the generator project for xUnit tests that use Roslyn's `CSharpGeneratorDriver` directly; the existing xUnit tooling does not host a generator
driver. Keep this test-only dependency separate from the example's analyzer project reference. Check its full license tree and lock dependencies where supported.

- **F1 and F2:** Update `Laravel.Tests/ExampleAppTests.cs` to build the real example route assembly without manual middleware or controller registrations.
  Assert `/api/hello`, `/api/users/42`, unmatched `/api` paths, and the nonmatching sibling preserve their responses and header behavior. Add a test with
  explicit concrete controller and middleware registrations proving the existing instance or factory and lifetime win, including registrations made before
  and after `WithRoutes<T>()`.
- **Discovery and emission:** Add xUnit generator-driver tests under `Laravel.Tests/` for interface inheritance, controller attribute symbol identity,
  accessible internal and nested classes, partial declarations, a type meeting both criteria, deterministic output, an empty compilation, abstract types,
  invalid generic and inaccessible concrete candidates, and user-defined same-named unrelated attributes. Assert emitted diagnostics and compilation success
  or failure, not just text. Generated output must not depend on where route mapping appears.
- **Runtime selection and lifetime:** Exercise two route definitions in one assembly, route definitions from two participating assemblies, no selected route
  assemblies, an assembly with no registry, two separate builders, and concurrent independent hosts. Assert registry invocation once per participating
  assembly per builder; assert scoped identity is shared within one request and differs across requests. Use test fixture types in the existing test project
  and real example assembly. For the no-registry case, compile and load a small route-definition assembly in memory using the existing Roslyn test dependency;
  do not create a standalone test app or a replacement test runner.
- **Failure paths:** Retain `ApplicationGroup_UnregisteredMiddleware_PropagatesNativeFailure` for a builder without selected route assemblies. Add a generated
  middleware with a deliberately missing constructor dependency and assert native failure remains visible. Add one test fixture registry attribute to the test
  assembly that normally succeeds and throws only when the current builder's services contain a test-specific sentinel descriptor. A test route definition
  in that assembly proves the failure: `Build()` propagates the exception before native host construction and does not map routes. Use a separate builder per
  test, not shared mutable state. Verify malformed candidates fail compilation with an identifying diagnostic. Existing mapping and disposal error tests pass.
- **Delivery:** Build the example through its project reference and verify the generated registry is present and used. Pack the framework with
  `dotnet pack Laravel/Laravel.csproj --no-restore` and inspect the resulting `.nupkg` for `analyzers/dotnet/cs/Laravel.Generators.dll`; ensure the generator
  is not a runtime dependency. Use normal .NET and archive-inspection tooling without committing generated build outputs.

The Qlty baseline is empty. Run the affected-path scan in Slice 1 and `qlty smells --all` at the final engineering gate.

## Acceptance criteria

- `builder.Build()` automatically applies generated scoped defaults for eligible types in each distinct registered route assembly before native host build.
- The example serves its middleware and controller endpoints without either manual registration. Scoped services follow native request scopes; explicit
  registrations remain authoritative. Builds for separate hosts do not share registration state.
- The generator emits deterministic, compilable registry code and clear diagnostics for unsupported concrete candidates. A route assembly without a registry
  retains existing explicit-DI behavior. Registry failure is visible and does not build a host or map routes.
- Native MVC discovery, middleware ordering, path matching, handler binding, duplicate route definition rejection, mapping cleanup, and original error
  propagation remain intact. The focused tests, required build, package check, and Qlty checks pass.

## Documentation updates

- `README.md` and `Laravel/README.md`: describe automatic registrations, marker attribute, scope, explicit overrides, analyzer delivery, and native escape hatches.
- `Laravel.ExampleApp/README.md`: describe the updated example and its assembly's route-definition requirement.
- `Laravel/AGENTS.md`: update build and service-registration invariants and retain native MVC and host boundaries.
- `docs/standards/glossary.md`: define the marker and generated assembly registry. Do not create an ADR; the repository prohibits ADR creation. Record rationale
  in `Laravel/README.md`. Do not link durable documentation to this plan.

## Plan validation

**Status:** Validated by feature-planning; workflow lenses and planning review are complete.

## Plan lifecycle

This plan is throwaway scaffolding, not durable documentation. Preserve the plan and sub-plans throughout implementation. After every sub-plan succeeds and
durable documentation lands, only the agent running `plan-execute` removes `docs/_planning/generated-service-registration/` and its entry in
`docs/_planning/_index.md`, subject to `docs/_planning/README.md` and file-deletion confirmation rules.
