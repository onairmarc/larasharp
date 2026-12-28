# Naming and casing

Name identifiers for their intent and use consistent C# casing.

Consistent, descriptive names make code easier to navigate without comments that repeat its shape.

**Rules:**

- Use PascalCase for types, methods, properties, constants, enum members, and C# source files, such as `RouteDefinition`.
- Use camelCase for parameters and local variables, such as `routeCount`.
- Use `_camelCase` for private fields, such as `_routeDefinitions`.
- Name directories for their purpose and match their established C# namespace casing.
- Use an abbreviation that a newcomer would need to look up only if the [glossary](../glossary.md) defines it.
- Name values for their purpose. If a name needs a comment to explain what it holds, rename it.

**Example:** Prefer `retryBudget` to `counter2`.

> Severity for plan review: **BLOCK**.
