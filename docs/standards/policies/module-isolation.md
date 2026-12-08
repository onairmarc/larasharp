# Module isolation

Independently owned domain modules expose their data and invariants through their own published services and contracts.

Direct access to another module's persistence couples consumers to its schema and bypasses the owner's rules. A service boundary protects both reads and writes.
Shared framework primitives are not domain data and can be shared without a service wrapper.

**Rules:**

- Route each cross-module read and write through a service method owned by the module that owns the data, starting with the first caller.
- Never import or query another domain module's models, repositories, query builders, or tables, or directly mutate its persistent state.
- Publish contract values rather than persistence objects. Keep internal jobs, handlers, HTTP layers, and helpers inside their owner.
- Signal across modules through events handled by the consuming module. Ask the owner to start its internal jobs rather than dispatching them directly.
- Apply the same boundaries to nested modules; a grouping directory is not an exception.
- Shared framework and shared-kernel primitives may be used across modules.
- Record long-lived published services, contracts, and events when domain modules are introduced, and update that record and tests when the boundary changes.

**Example:** A billing module asks an account service for account status and calls that service to change it. It does not query or update the account module's
database directly.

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

### Published surface per module

The current shipping library is a single framework project. Record each independently owned domain module's services, events, and contract types when such
modules are introduced.

### When the boundary moves

Coordinate with the owner, update the published-surface record and module guidance, and cover the contract with tests. Remove consumers before removing a
published touchpoint.
