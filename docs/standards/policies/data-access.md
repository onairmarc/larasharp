# Data access

Use Entity Framework Core and LINQ for application data access; keep provider-specific details behind the data-access boundary.

LINQ queries use mapped properties that the compiler can check. Handwritten SQL can bypass those mappings and query filters. Some provider and migration
operations need SQL that the query API cannot express.

**Rules:**

- Use Entity Framework Core and LINQ by default for reads and writes. Access another domain's data through its [owning service](./module-isolation.md), even when
  both models share a `DbContext`.
- Permit parameterized SQL in provider and migration internals and in documented cases that Entity Framework Core cannot express.
- Keep transactions and provider-specific operations at the data-access boundary.
- Scope queries to the data needed. Paginate, filter, or aggregate at the source instead of loading an unbounded growing table.
- For a calculation that cannot run through the data-access layer, process a bounded result set in application code where practical.
- A qualified column or field identifier passed to a builder is an identifier, not a raw query.

**Example:**

The example app maps [Widget](../../../src/LaraSharp.ExampleApp/Models/Widget.cs) in
[ExampleDbContext](../../../src/LaraSharp.ExampleApp/Database/ExampleDbContext.cs). To count widgets in stock, replace
`SELECT COUNT(*) FROM widgets WHERE quantity > 0` and a manual scalar cast with a typed query that returns a single number:

```csharp
var inStock = await context.Set<Widget>().CountAsync(widget => widget.Quantity > 0, cancellationToken);
```

When a documented exception needs SQL, pass values as parameters instead of concatenating them into the query.

> Severity for plan review: **BLOCK**.
