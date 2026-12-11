# Typed Application Options — Implementation Plan

## Goal

Give applications and tests one typed way to configure the native host at startup, and stop the MVC route tests from patching MVC after the fact. The framework adds
`ApplicationOptions` in the `Laravel` namespace carrying `Args`, `ApplicationName`, `EnvironmentName`, `ContentRootPath`, and `WebRootPath`; `Application.Configure` gains
options overloads; `CommandApplication` carries those options through web, migrate, rollback, and publish paths while replacing only `Args` with the host arguments after
the application-level `--`. The MVC tests use `ApplicationOptions.ApplicationName` so native discovery runs the same way it does in a real application, assert that
`AttributedController` is actually discovered, and drop the `AddApplicationPart` workaround and its dead controller fixtures. Success means the test suite fails when
native MVC discovery breaks under any runner, and a developer can set host startup settings without constructing native types or mutating environment variables.

## Fragility audit report

**Executive summary.** The audit covered the host-construction entry points in `Laravel/Application.cs` and `Laravel/CommandApplication.cs`, the test host identity in
`Laravel.Tests/Routing/MvcRouteTests.cs`, and the planned options type. Two current findings are validated (F1 medium, F2 medium). Four failure paths are introduced by
the new options flow and must be handled by the plan (N1 low, N2 medium, N3 medium, N4 low). No high-severity chain exists. The highest-impact chain is F1: a test helper
that looks runner-independent leaves the `null` branch unpatched, so the controller test still returns 404 under an IDE runner and the suite silently stops testing native
MVC.

**Validated findings.**

- **F1 — The MVC helper patches only one branch, so the reported test still fails outside `dotnet test`.** Severity: medium. Confidence: high.
  `Laravel.Tests/Routing/MvcRouteTests.cs:24-29` returns `services.AddControllers()` when `configure is null` and applies `.AddApplicationPart(...)` only to the
  `AddControllers(configure)` branch. `TypedRoute_BindsValuesAndHidesUnregisteredActions` (line 37) and `EarlyDiscovery_UsesNativeMvcServices` (line 174) call the helper
  with no callback, so they never add the part. Under `dotnet test`, `Laravel.Tests` is the entry assembly and MVC's `PopulateDefaultParts(environment.ApplicationName)`
  finds the controllers accidentally. Under an IDE runner with a foreign entry assembly, discovery loads that assembly instead: the reproduced outcome was
  `GET /native -> 404 NotFound`, and setting `ApplicationName` to `Laravel.Tests` produced `200 OK` with the `X-Filtered` header. Causal relevance: the plan replaces the
  helper with explicit application identity, so the test must configure the host the way an application does rather than patching the part list. Required behavior: the
  MVC test host sets `ApplicationName` before `AddControllers()` and discovers `AttributedController` without `AddApplicationPart`.
- **F2 — The discovery test passes with zero controllers.** Severity: medium. Confidence: high. `Laravel.Tests/Routing/MvcRouteTests.cs:176-178` resolves
  `IActionDescriptorCollectionProvider.ActionDescriptors` and asserts only that the collection is non-null; an empty collection satisfies the assertion. Causal relevance:
  the plan changes this test and relies on it to prove discovery. Required behavior: the test asserts a `ControllerActionDescriptor` whose controller type is
  `AttributedController`, so a discovery regression fails at the cause instead of surfacing later as a 404 or not at all.

**New-flow failure paths.** These are not current defects; they are reachable error paths created by the new API and must be implemented and tested.

- **N1 — Null options or arguments.** `new ApplicationOptions(null!)` and `Application.Configure((ApplicationOptions)null!)` would otherwise throw a
  `NullReferenceException` from property mapping. Required handling: validate and throw `ArgumentNullException` at the public boundary. Focused tests:
  `ApplicationOptions_NullArguments_Throws`, `Configure_NullOptions_Throws`.
- **N2 — Command mode drops a host setting while replacing arguments.** `CommandApplication` derives a new options instance for the host arguments after `--`. A copy that
  omits `ApplicationName` or `ContentRootPath` silently changes the command host's identity and content root. Required handling: one internal `WithArgs` method copies
  every setting; no hand-built `WebApplicationOptions` in command mode. Focused test: `Commands_Options_PreserveHostSettingsAndHostArguments`.
- **N3 — Publish and migrate paths bypass the options.** `migrate`, `migrate:rollback`, and `migrate:publish` each construct a host. If any keeps calling
  `Application.Configure(hostArgs)` with only the split array, it discards the options. Required handling: every command path constructs its host through
  `Application.Configure(options)` or `Application.Configure(options.WithArgs(hostArgs))`. Focused tests:
  `Commands_Options_PreserveHostSettingsAndHostArguments`, `Publish_Options_ReachPublicationHost`.
- **N4 — Explicit options values and host arguments disagree.** Native `WebApplicationOptions` precedence lets an explicit `EnvironmentName` or `ApplicationName` override
  the matching command-line host setting. Required behavior: keep native precedence, document it, and test it with `Commands_OptionsEnvironment_OverridesHostArguments`.

**Simplification assessment.** The smallest safe shape is one data type plus one internal mapping method. A nested `WebApplicationOptions` property was rejected because
it forces developers to know the native type, which defeats the requested surface. An interface or factory for the options type was rejected: there is one implementation
and one mapping. `ApplicationOptions` is a snapshot: the constructor copies `Args`, `WithArgs` copies every setting, and no code mutates an options instance after
creation. Removing the `WithDatabase(..., migrateOnStartup)` parameter was rejected because the fluent API remains the canonical control for that behavior; duplicating it
in options would create two sources of truth.

**Coverage record.** Reviewed: `Laravel/Application.cs`, `Laravel/CommandApplication.cs`, `Laravel/Foundation/ApplicationBuilder.cs`, and the MVC test file. Explicit
skips:automatic application-part registration from `WithRoutes<T>` (contradicts native MVC ownership), a process-wide `DOTNET_APPLICATIONNAME` shim (hides identity in
test infrastructure), changing the startup-migration default (out of scope), and simulating a foreign entry assembly inside the suite (would require a bespoke harness
forbidden by the delivery constraints). Rejected speculative candidates: "the caller may mutate the args array" (the snapshot copy removes the reachable path),
"ContentRootPath may not exist" (native host construction owns that validation), and "MVC may inspect a different assembly" (the application-name contract is the
supported native behavior).

**Remediation order.** F1 and F2 are resolved in Slice 1 together with the options API they depend on. N1 and N4 are resolved in Slice 1; N2 and N3 in Slice 2. No
remediation depends on a later slice.

## Out of scope

- Moving `migrateOnStartup` from `WithDatabase(...)` into options, changing its opt-in default, or changing when startup migrations run.
- Automatically registering MVC application parts from `WithRoutes<T>` or registering route assemblies with MVC.
- Replacing native MVC discovery or the `[Laravel.Http.Controller]` convention.
- A process-wide application-name or environment shim in `TestingEnvironment`.
- Host settings beyond the five native startup settings listed in the Goal.
- New `appsettings` keys, environment-variable contracts, or command-line switches.
- Architecture decision records; the repository's documentation policy forbids creating them.

## Affected components

| Component / Module                              | Change type | Summary of change                                                                                             |
|-------------------------------------------------|-------------|---------------------------------------------------------------------------------------------------------------|
| `Laravel/ApplicationOptions.cs`                 | New         | Typed host startup settings, native mapping, and command host-argument derivation.                            |
| `Laravel/Application.cs`                        | Modified    | Options overloads for builder and command-aware startup; existing array overloads delegate.                   |
| `Laravel/CommandApplication.cs`                 | Modified    | Carries options across web, migrate, rollback, and publish host construction.                                 |
| `Laravel.Tests/ApplicationTests.cs`             | Modified    | Host settings, arguments, and null-input coverage for the new API.                                            |
| `Laravel.Tests/DatabaseCommandTests.cs`         | Modified    | Command-mode options retention, host-argument split, and precedence coverage.                                 |
| `Laravel.Tests/PublishMigrationCommandTests.cs` | Modified    | Publication host receives options.                                                                            |
| `Laravel.Tests/TestSupport/PublishCommand.cs`   | Modified    | Options-based publication command helper.                                                                     |
| `Laravel.Tests/TestSupport/LaravelTestHost.cs`  | New         | Test host options that declare the test assembly as the application assembly.                                 |
| `Laravel.Tests/Routing/MvcRouteTests.cs`        | Modified    | Uses test host options, removes `AddApplicationPart`, strengthens discovery assertion, removes dead fixtures. |
| `Laravel/README.md`                             | Modified    | Documents typed host options, command-mode arguments, and MVC discovery identity.                             |
| `Laravel/AGENTS.md`                             | Modified    | Records the single host-settings mapping and the application-name invariant.                                  |
| `docs/standards/glossary.md`                    | Modified    | Adds the application options term.                                                                            |
| `docs/_planning/_index.md`                      | Modified    | Lists this plan while active; removes the row when the plan directory is deleted.                             |

## Delivery constraints

Reproduce these verbatim — they bind the implementing agent:

- **Vertical slice.** This unit of work cuts through every layer it touches — schema, domain, service, transport, UI — and ends with that behavior wired up and
  observable. Nothing is left registered, injected, or created but uncalled, and wiring is never deferred to a later unit.
- **In place, on the current branch — unless it is main.** Before the first change, run `git rev-parse --abbrev-ref HEAD` to read the branch actually checked out; never
  assume from memory or from this document. If it is not the repository's main branch, work in place on it. If it is main, run `git checkout -b <descriptive-branch-name>`
  first and work on that new branch. Either way, do not switch to an existing branch, merge, or use a git worktree.
- **Repository-native verification.** Use the project's own test framework and runner command (`dotnet test Laravel.Tests/Laravel.Tests.csproj`) with its existing test
  directories, base classes, and factories. Run the suite scoped to the module (s) this unit touched — never the whole-repo suite; run each touched module's suite
  separately when the work spans several — and keep the runner's parallel flag. Do not write throwaway driver scripts, scratch runners, sandbox projects, or bespoke
  assertion helpers.

## Architecture

### One options type, one native mapping

`Laravel/ApplicationOptions.cs` defines a sealed class in the `Laravel` namespace:

```csharp
public sealed class ApplicationOptions
{
    private readonly string[] _args;

    public ApplicationOptions(string[] args)
    {
        ArgumentNullException.ThrowIfNull(args);
        _args = [.. args];
    }

    public IReadOnlyList<string> Args => _args;
    public string? ApplicationName { get; init; }
    public string? EnvironmentName { get; init; }
    public string? ContentRootPath { get; init; }
    public string? WebRootPath { get; init; }

    internal WebApplicationOptions ToWebApplicationOptions() => new()
    {
        Args = [.. _args],
        ApplicationName = ApplicationName,
        EnvironmentName = EnvironmentName,
        ContentRootPath = ContentRootPath,
        WebRootPath = WebRootPath,
    };

    internal ApplicationOptions WithArgs(string[] args) => new(args)
    {
        ApplicationName = ApplicationName,
        EnvironmentName = EnvironmentName,
        ContentRootPath = ContentRootPath,
        WebRootPath = WebRootPath,
    };
}
```

The constructor is the only input boundary: it validates and snapshots the argument array behind a read-only property, so a caller cannot mutate the options after passing
them to `Application.Configure`. `ToWebApplicationOptions` is the only place that maps Laravel options to the native type. `WithArgs` is the only place that derives a
command host's options, so a new host setting cannot be forgotten in one command path. The type intentionally does not carry `migrateOnStartup`;
`WithDatabase(..., migrateOnStartup)` remains the canonical fluent control for that behavior. Unset properties keep native defaults: the host derives the application name
from the entry assembly and reads the environment and content root from the ambient configuration.

`ApplicationName` is operationally significant: ASP.NET Core MVC resolves `IHostEnvironment.ApplicationName` and calls `ApplicationPartManager.PopulateDefaultParts` for
that assembly when `AddControllers()` runs. A test runner's entry assembly is not guaranteed to be the test assembly, so the test host must declare its identity before
services are added. Options set it at host construction, which is the same point an application sets `WebApplicationBuilder` options.

### Application overloads delegate to one path

`Laravel/Application.cs` keeps every existing signature and adds options overloads:

```csharp
public static ApplicationBuilder Configure(string[] args) => Configure(new ApplicationOptions(args));

public static ApplicationBuilder Configure(ApplicationOptions options)
{
    ArgumentNullException.ThrowIfNull(options);
    return new(WebApplication.CreateBuilder(options.ToWebApplicationOptions()));
}

public static CommandApplication Configure(ApplicationOptions options, Action<ApplicationBuilder> configure) =>
    new(options, configure);

public static CommandApplication ConfigureCommands(ApplicationOptions options, Action<ApplicationBuilder> configure) =>
    Configure(options, configure);
```

The existing `Configure(string[], Action<ApplicationBuilder>)` and `ConfigureCommands(string[], Action<ApplicationBuilder>)` overloads delegate to the options versions.
Existing call sites remain source-compatible; the native builder now receives the snapshot from `ApplicationOptions` rather than the caller's array directly.

### Command mode replaces only host arguments

`CommandApplication` stores `ApplicationOptions` instead of `string[]`. Mode detection and the `--` split read `options.Args`:

- Web mode passes the original options to `Application.Configure(options)`.
- Command mode splits at the first `--`; command arguments go to Spectre.Console, and host arguments after the separator produce
  `options.WithArgs(hostArgs)`.
- `MigrationCommandExecutor` receives the derived options and constructs its host through `Application.Configure(options)`.
- `migrate:publish` constructs its host through `Application.Configure(options.WithArgs(hostArgs))`.

Explicit options values override the matching host arguments because `WebApplicationOptions.ApplicationName`, `EnvironmentName`, `ContentRootPath`, and `WebRootPath` are
applied by `WebApplicationBuilder` before command-line configuration. That is native precedence, not a Laravel-specific rule, and the plan tests it rather than hiding it.
Command names and command options before `--` never enter host configuration.

### Test host identity

`Laravel.Tests/TestSupport/LaravelTestHost.cs` is a named support type, matching the repository's test-helper policy:

```csharp
static class LaravelTestHost
{
    // MVC discovers controllers from the host application name. A test runner's entry assembly is not the test assembly.
    public static ApplicationOptions Options() => new([])
    {
        ApplicationName = typeof(LaravelTestHost).Assembly.GetName().Name!,
    };
}
```

`MvcRouteTests` calls `Application.Configure(LaravelTestHost.Options())`, then native `AddControllers()` or `AddControllers(configure)`. The `AddApplicationPart` helper
is deleted. `EarlyDiscovery` asserts a discovered `ControllerActionDescriptor` for `AttributedController` instead of a non-null collection. Dead fixtures
(`ValuesController`, `TestActionMetadataAttribute`, `ConstrainedController`, `MethodConstraintAttribute`) are removed because no test references them.

## Implementation steps

### Slice 1 — Typed host settings and honest MVC discovery

Observable: `Application.Configure(new ApplicationOptions(...))` produces a builder whose native environment has the requested application name, environment name, content
root, and web root, and whose arguments reach native configuration. The MVC tests use that options surface to declare the test assembly as the application assembly,
discover `AttributedController` without `AddApplicationPart`, and fail at the discovery assertion instead of as a later 404.

1. Create `Laravel/ApplicationOptions.cs` with the type and members shown in Architecture. Use `using Microsoft.AspNetCore.Builder;` for `WebApplicationOptions`.
2. Modify `Laravel/Application.cs`: replace `Configure(string[] args)` with a delegation to `Configure(new ApplicationOptions(args))`, add
   `Configure(ApplicationOptions)` with the null guard, and leave the existing command-aware overloads untouched until Slice 2.
3. Add to `Laravel.Tests/ApplicationTests.cs`:
    - `Configure_Options_ApplyHostSettings`: create a temporary directory with `Directory.CreateTempSubdirectory`, set all four host properties, build the builder, and
      assert `NativeBuilder.Environment.ApplicationName`, `.EnvironmentName`, `.ContentRootPath`, and `.WebRootPath` equal the requested values normalized with
      `Path.GetFullPath`. Delete the directory in `finally`.
    - `Configure_OptionsArguments_ReachNativeConfiguration`: configure `new ApplicationOptions(["--example=value"])`, build, and assert
      `app.Configuration["example"] == "value"`.
    - `ApplicationOptions_NullArguments_Throws`: `Assert.Throws<ArgumentNullException>(() => new ApplicationOptions(null!))`.
    - `Configure_NullOptions_Throws`: `Assert.Throws<ArgumentNullException>(() => Application.Configure((ApplicationOptions)null!))`.
4. Create `Laravel.Tests/TestSupport/LaravelTestHost.cs` with the `Options()` helper shown in Architecture and the explanatory comment.
5. Modify `Laravel.Tests/Routing/MvcRouteTests.cs`:
    - Add `using Laravel.Tests.TestSupport;` and `using Microsoft.AspNetCore.Mvc.Controllers;`.
    - Delete `AddTestControllers`.
    - In `TypedRoute_BindsValuesAndHidesUnregisteredActions`, use `Application.Configure(LaravelTestHost.Options()).WithRoutes<MvcRoutes>()` and
      `builder.NativeBuilder.Services.AddControllers()`.
    - In `EarlyDiscovery_UsesNativeMvcServices`, use the same builder and `AddControllers()`, then assert
      `Assert.Contains(descriptors.Items.OfType<ControllerActionDescriptor>(), descriptor => descriptor.ControllerTypeInfo.AsType() == typeof(AttributedController))`.
      Rename the test to `EarlyDiscovery_DiscoversAttributedController`.
    - In `Build_AlteredMvcModel_DoesNotBlockNativeRouting` and `Build_MvcConvention_DoesNotBlockNativeRouting`, use the same builder and
      `builder.NativeBuilder.Services.AddControllers(options => options.Conventions.Add(...))`.
    - Delete `ValuesController`, `TestActionMetadataAttribute`, `ConstrainedController`, and `MethodConstraintAttribute`.
    - Remove any using directive that becomes unused; the build treats warnings as errors.
6. Update `Laravel/README.md`: add an Application options row to the Structure table, and in the Application lifecycle section show
   `Application.Configure(new ApplicationOptions(args) { ApplicationName = "MyApp" })`. State that unset settings use native defaults, `Args` is the raw command line, and
   `ApplicationName` controls native MVC part discovery when the entry assembly is not the application assembly.
7. Update `Laravel/AGENTS.md` under Invariants: typed host settings live in `ApplicationOptions` and map once to `WebApplicationOptions`; `ApplicationName` governs native
   MVC discovery for hosts whose entry assembly differs from the application assembly.
8. Update `docs/standards/glossary.md` with **Application options** — typed native host startup settings passed to `Application.Configure`.
9. Verify: `dotnet build Laravel.sln --no-restore`, `dotnet test Laravel.Tests/Laravel.Tests.csproj`, and
   `qlty smells Laravel/Application.cs Laravel/ApplicationOptions.cs`. The Qlty baseline has no findings in either file; the slice must not add one. Qlty excludes test
   files from `qlty smells --all`; no test-file Qlty step is assigned.

## Final steps

1. **Change audit.** Load the `change-audit` skill with the `skill` tool. Audit every file changed on this branch for data-structure, state-representation, and
   control-flow simplifications, implement the accepted fixes, and ensure `dotnet test Laravel.Tests/Laravel.Tests.csproj` passes.
2. **Fragility verification.** Load the `fragility-verify-changes` skill with the `skill` tool after the change audit. Follow
   `~/.agents/skills/fragility-commons/verification-contract.md`; remediate every eligible proved finding in this same execution, run the focused tests, and re-verify
   until clean. Do not create another plan.
3. **Final verification and plan closure.** Run `dotnet build Laravel.sln --no-restore`, `dotnet test Laravel.Tests/Laravel.Tests.csproj`, and
   `qlty smells --all` from the repository root. Compare the Qlty result with the baseline: `MigrationPublisher.cs` complexity, `ApplicationBuilder.cs` total and
   `WithDatabase` complexity, and `MigrationSourceGenerator.cs` complexity remain unchanged; no new smell may appear. Remove the row for this plan from
   `docs/_planning/_index.md`, delete the `docs/_planning/application-options/` directory, and commit the implementation, durable documentation, index update, and plan
   deletion together as one focused change.

## Acceptance criteria

- `ApplicationOptions` exposes only `Args`, `ApplicationName`, `EnvironmentName`, `ContentRootPath`, and `WebRootPath`; its constructor rejects null arguments and
  snapshots the array; `ToWebApplicationOptions` is the only native mapping.
- `Application.Configure(new ApplicationOptions(...))` applies all four host settings and passes args to native configuration; null options and null args throw
  `ArgumentNullException`.
- `Application.ConfigureCommands(new ApplicationOptions(...), configure)` applies options to web, migrate, rollback, and publish host construction; host arguments after
  `--` replace only `Args`; explicit options settings override matching host arguments; command arguments do not leak into host configuration.
- `MvcRouteTests` contains no `AddApplicationPart` call or `AddTestControllers` helper; it sets `ApplicationName` through `LaravelTestHost.Options()` before
  `AddControllers()`; `EarlyDiscovery_DiscoversAttributedController` asserts a `ControllerActionDescriptor` for `AttributedController`; dead fixture types are removed.
- `Laravel/README.md`, `Laravel/AGENTS.md`, and `docs/standards/glossary.md` describe the options surface and application-name behavior; no ADR is created.
- `dotnet build Laravel.sln --no-restore`, `dotnet test Laravel.Tests/Laravel.Tests.csproj`, and `qlty smells --all` pass; the Qlty baseline is unchanged.

## Configuration

No new `appsettings` key, environment variable, or command-line switch is introduced. `ApplicationOptions` is code-level startup configuration for the five native host
settings; unset properties keep native defaults. `WithDatabase(..., migrateOnStartup)` and its current opt-in default are unchanged.

## Migration

No database migration is required. No table, column, or data change is part of this work.

## Tests

The repository uses xUnit v3 with `Microsoft.NET.Test.Sdk` and ASP.NET Core TestHost. Every test below lives in `Laravel.Tests/` and uses the existing naming convention
`Method_Condition_Expected`. The runner is `dotnet test Laravel.Tests/Laravel.Tests.csproj`; run it after each slice and before the next slice starts.

| Slice | Coverage                                                                            | Test file and scenarios                                                                                                                                                                                                                                                                                                                                                                                                                   |
|-------|-------------------------------------------------------------------------------------|-------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------|
| 1     | Integration: builder environment and configuration; end-to-end native MVC discovery | `Laravel.Tests/ApplicationTests.cs`: `Configure_Options_ApplyHostSettings` (all four settings), `Configure_OptionsArguments_ReachNativeConfiguration`, `ApplicationOptions_NullArguments_Throws`, `Configure_NullOptions_Throws`. `Laravel.Tests/Routing/MvcRouteTests.cs`: `TypedRoute_BindsValuesAndHidesUnregisteredActions` still serves `/native`; `EarlyDiscovery_DiscoversAttributedController` asserts the controller descriptor. |
| 2     | Integration: command and publication host construction                              | `Laravel.Tests/DatabaseCommandTests.cs`: `Commands_Options_PreserveHostSettingsAndHostArguments`, `Commands_OptionsEnvironment_OverridesHostArguments`. `Laravel.Tests/PublishMigrationCommandTests.cs`: `Publish_Options_ReachPublicationHost`.                                                                                                                                                                                          |

Qlty is available and configured. Baseline findings are in `Laravel/Database/Internal/MigrationPublisher.cs`, `Laravel/Foundation/ApplicationBuilder.cs`, and
`Laravel.Generators/MigrationSourceGenerator.cs`; none are in the files this plan changes. Slice 1 runs
`qlty smells Laravel/Application.cs Laravel/ApplicationOptions.cs`, Slice 2 runs `qlty smells Laravel/Application.cs Laravel/CommandApplication.cs`, and the final step
runs `qlty smells --all` and compares against the baseline. No baseline smell is assigned for removal; changed code must introduce none. Test files are excluded from the
default Qlty scan.

## Documentation updates

- `Laravel/README.md`: Structure table row; Application lifecycle snippet and explanation of host settings, raw `Args`, command-mode host arguments, and native MVC
  discovery identity.
- `Laravel/AGENTS.md`: options mapping invariant, command-mode options carrier, and application-name invariant.
- `docs/standards/glossary.md`: **Application options** term.
- `docs/_planning/_index.md`: add this plan while active; remove the row when the plan directory is deleted.
- No ADR: the repository's Documentation policy forbids creating them.

## Plan validation

**Status:** Validated by feature-planning; workflow lenses and planning review are complete.

## Plan lifecycle

This plan is throwaway scaffolding. Preserve it until every slice and the final gates succeed. The agent running `plan-execute` removes the
`docs/_planning/application-options/` directory and its `_index.md` row in the same change as the implementation and durable documentation. Do not link durable docs or
code comments to this plan.
