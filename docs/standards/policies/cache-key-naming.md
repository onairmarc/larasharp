# Cache key naming

Use colon-separated, lowercase `snake_case` segments for framework-owned cache and lock keys.

A single convention makes key families readable and helps operators find related entries. Consistent spelling also keeps all participants using the same lock.

**Rules:**

- Use keys such as `billing:invoice:123` and `billing:invoice_charge:123`.
- Scope a lock to the entity it protects; see [concurrency guards](./concurrency-guards.md).
- Define each repeated fixed prefix as a named constant; see [no magic values](./no-magic-values.md).
- Preserve existing keys with older conventions unless every reader and writer is renamed together in a coordinated change.
- When removing an existing key, use the exact key that wrote it rather than changing its spelling on the removal side.

**Example:** Use `billing:invoice_charge:123`, not a mixture such as `billing.invoice-charge:123`.

> Severity for plan review: **WARN**.
