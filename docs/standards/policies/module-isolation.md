# Module isolation

Independently owned domain modules expose their data and invariants through their own published services and contracts.

Direct access to another module's persistence couples consumers to its schema and bypasses the owner's rules. A service boundary protects both reads and writes.
Shared framework primitives are not domain data and can be shared without a service wrapper.
See [the reach model](#the-reach-model) for permitted calls and [when the boundary moves](#when-the-boundary-moves) for contract changes.

**Rules:**

- Route each cross-module read and write through a service method owned by the module that owns the data, starting with the first caller.
- Never import or query another domain module's models, repositories, query builders, or tables, or directly mutate its persistent state.
- Publish contract values rather than persistence objects. Keep internal jobs, handlers, HTTP layers, and helpers inside their owner.
- Signal across modules through events handled by the consuming module. Ask the owner to start its internal jobs rather than dispatching them directly.
- Apply the same boundaries to nested modules; a grouping directory is not an exception.
- Shared framework and shared-kernel primitives may be used across modules.
- Record long-lived published services, contracts, and events when domain modules are introduced, and update that record and tests when the boundary changes.

**Example:** An application can read `SessionLifetime` directly from a `BrowserAuthOptions` value it owns. To read or change account status owned by a
separate domain, call the account service. A shared `DbContext` does not grant access to another domain's tables.

> Severity for plan review: **BLOCK**.

---

## The reach model

The owner controls its data, rules, persistence, and internal background work. Other modules depend on published service methods, events, and contract values,
not the owner's persistence implementation. The boundary applies to reads as well as writes and is an intentional exception to
[simplicity first](./simplicity-first.md).

| Touchpoint                                                | Allowed | Reason                                         |
|-----------------------------------------------------------|---------|------------------------------------------------|
| Call a published service or receive a published contract  | Yes     | The owner controls the operation and contract. |
| Subscribe to a published event                            | Yes     | The consumer owns its handler.                 |
| Query, join, or import another module's persistence types | No      | This exposes the owner's data model.           |
| Write another module's state or dispatch its internal job | No      | This bypasses the owner.                       |
| Reimplement another module's invariants                   | No      | The owner must make its own decisions.         |
| Use shared framework primitives                           | Yes     | They do not expose domain-owned data.          |

### Published contracts

A published contract identifies the operations, events, and values that other modules can rely on. C# `public` visibility alone does not make a helper or
persistence type part of that contract.

Use native C# values for in-process calls. Return the data the caller needs without exposing a tracked entity or a query that runs against the owner's tables.
Use [typed transfer objects](./data-transfer-objects.md) at serialization boundaries.

### Writing the service method

Name the operation for the behavior the consumer needs. Resolve the owner's published service through dependency injection. Keep validation, persistence,
events, and internal job dispatch with the owner. A service method that protects domain data earns its place even with one caller.

For example, billing can call `accounts.GetStatus(accountId)` to read a status and `accounts.Suspend(accountId)` to request a change. The account service
checks whether suspension is allowed, saves the change, and publishes the event. Billing owns its reaction to that event.

### Published surface per module

LaraSharp has no independently owned business domains yet. The projects below define build and integration boundaries. A project reference alone does not
create a business domain or require an extra service. Record any new domain's owner, published operations, events, and contract types here.

| Owner | What other projects can rely on |
| --- | --- |
| [LaraSharp](../../../src/LaraSharp/README.md) | Runtime APIs for application setup, routing, auth, providers, and migrations. |
| [LaraSharp.Generators](../../../src/LaraSharp.Generators/README.md) | Compile-time model and service registries, eligibility checks, and middleware diagnostics. |
| [LaraSharp.Analyzers](../../../src/LaraSharp.Analyzers/README.md) | C# style diagnostics, independent of registry generation. |
| [LaraSharp.ExampleApp](../../../src/LaraSharp.ExampleApp/README.md) | A runnable consumer that exercises application setup and integration with a package. |
| [LaraSharp.ExamplePackage](../../../src/LaraSharp.ExamplePackage/README.md) | An opt-in provider for package services, routes, and migrations. |
| [LaraSharp.Tools](../../../src/LaraSharp.Tools/README.md) | Commands invoked by GitHub workflows. The runtime has no dependency on this executable. |

The [NuGet package](../../../src/LaraSharp/LaraSharp.csproj) ships the runtime and both Roslyn assemblies. The generator and analyzer run at compile time.
Keep test fixtures in the [owning suite](./test-helper-classes.md). `docs/` and `site/` are outside the .NET solution.

### When the boundary moves

- Coordinate changes with the owner. Update the [published surface](#published-surface-per-module), the owning module's `AGENTS.md`, and contract tests in
  the same change as the public contract.
- Migrate all consumers before removing a contract. Check [compatibility commitments](./forwarding-and-compatibility.md) for independently deployed clients.
