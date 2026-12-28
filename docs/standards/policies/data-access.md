# Data access

Use Entity Framework Core and LINQ for application data access; keep provider-specific details behind the data-access boundary.

Typed queries make data access easier to maintain and analyze. Some database operations need SQL that the query API cannot express, so the policy permits a
documented, parameterized escape hatch rather than hiding those operations.

**Rules:**

- Use Entity Framework Core and LINQ by default for reads and writes.
- Permit parameterized SQL in provider and migration internals and in documented cases that Entity Framework Core cannot express.
- Keep transactions and provider-specific operations at the data-access boundary.
- Scope queries to the data needed. Paginate, filter, or aggregate at the source instead of loading an unbounded growing table.
- For a calculation that cannot run through the data-access layer, process a bounded result set in application code where practical.
- A qualified column or field identifier passed to a builder is an identifier, not a raw query.

**Example:**

To count an account's invoices, use `context.Invoices.Count(invoice => invoice.AccountId == accountId)` so the database returns a single number.
When a documented exception needs SQL, parameterize values instead of interpolating them into a query.

> Severity for plan review: **BLOCK**.
