# Strong typing

Use explicit, strongly typed contracts for parameters, return values, and structured data.

Named types let the compiler, IDE, and readers verify a data shape instead of reconstructing string keys from its producers and consumers.

**Rules:**

- Use C# classes, records, or structs for named data shapes, not loosely keyed dictionaries used as transfer objects.
- Use enums for fixed sets such as statuses or modes; see [no magic values](./no-magic-values.md).
- Use generic collections for genuine homogeneous collections, iteration, and lookup.
- Give public APIs the strictest practical type. Never widen a return type to avoid a cast at one call site.
- Respect nullable reference annotations and declare collection element types.

**Example:** Accept a `RouteOptions` record with typed properties rather than a `Dictionary<string, object>` with implicit keys.

> Severity for plan review: **BLOCK**.
