# Strong typing

Use explicit, strongly typed contracts for parameters, return values, and structured data.

Named types let the compiler, IDE, and readers verify a data shape instead of reconstructing string keys from its producers and consumers.

**Rules:**

- Use C# classes, records, or structs for named data shapes, not loosely keyed dictionaries used as transfer objects.
- Use enums for fixed sets such as statuses or modes; see [no magic values](./no-magic-values.md).
- Use generic collections for genuine homogeneous collections, iteration, and lookup.
- Give public APIs the strictest practical type. Never widen a return type to avoid a cast at one call site.
- Respect nullable reference annotations and declare collection element types.

**Example:** [BrowserAuthOptions](../../../src/LaraSharp/Auth/BrowserAuthOptions.cs) expresses `SessionLifetime` as a `TimeSpan` and optional `LoginPath`
as `string?`. Callers can distinguish an omitted path from a required value and specify a duration without guessing its unit.

> Severity for plan review: **BLOCK**.
