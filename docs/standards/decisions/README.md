# Architecture decisions

Keep the reasoning behind a significant decision alongside the contract it explains. The [documentation policy](../policies/documentation.md) prohibits new
architecture decision records (ADRs). Preserve existing decision documents.

Record decisions that affect public contracts, ownership across projects, runtime choices, or persistent data. For local implementation details, follow the
[code comments policy](../policies/code-comments.md).

## Where to write

- Explain public behavior and tradeoffs in the owning module’s `README.md`. Link to that section from its `AGENTS.md` when an agent needs the constraint.
- For rules across modules, update the owning [policy](../policies.md) and its rationale. Keep the index for navigation.
- For a change to what ships in the framework package, update the [project boundaries](../policies/module-isolation.md#published-surface-per-module) and the
  affected module guides. Explain which consumers need to rebuild or change their references.
- Move lasting guidance out of [implementation plans](../../_planning/README.md) before removing them.

## What to cover

Describe the context and alternatives, the decision and its scope, and the consequences for callers or maintainers. When a decision changes, update the same
section and explain any migration or compatibility costs.

For example, the [application lifecycle](../../../src/LaraSharp/README.md#application-lifecycle) explains why the wrapper supports asynchronous disposal, who
owns the host once the run loop starts, and what callers must do if URL setup fails.
