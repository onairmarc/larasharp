# No magic values

Give domain concepts, meaningful thresholds, and repeated fixed identifiers a named definition.

Names explain intent and keep a change to a value from requiring scattered edits.

**Rules:**

- Use enums for fixed statuses, types, roles, channels, and kinds.
- Define fixed queue, event, and header names once. Name cache prefixes when repeated; let the lock abstraction own lock keys.
- Name meaningful numeric values such as timeouts and retry limits unless a named policy property already states their purpose and unit.
- Search existing types and constants before adding another definition. Place shared definitions with their owning component and use PascalCase for C# constants.

**Example:** Compare a value with `RouteStatus.Active`, not an unexplained string literal.

> Severity for plan review: **WARN**.
