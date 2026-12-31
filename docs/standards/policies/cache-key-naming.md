# Cache key naming

If a framework component adds cache or lock keys, use colon-separated, lowercase `snake_case` segments for new keys.

A single convention makes key families readable and helps operators find related entries. Consistent spelling also keeps all participants using the same lock.

**Rules:**

- Use the same convention for reads, writes, removals, and locks. For example, `billing:invoice:123` identifies a cached invoice and
  `billing:invoice_charge:123` identifies its charge lock.
- Scope a lock to the entity it protects; see [concurrency guards](./concurrency-guards.md).
- Define each repeated fixed prefix as a named constant; see [no magic values](./no-magic-values.md).
- Preserve existing keys with older conventions unless every reader and writer is renamed together in a coordinated change.
- When removing an existing key, use the exact key that wrote it rather than changing its spelling on the removal side.

**Example:** A component under `src/LaraSharp/` that owns an invoice charge lock could define its repeated prefix alongside the lock operation. For invoice
123, this produces `billing:invoice_charge:123`. Mixing separators as in `billing.invoice-charge:123` would select a different lock.

```csharp
private const string InvoiceChargePrefix = "billing:invoice_charge";

private static string ChargeKey(long invoiceId) => $"{InvoiceChargePrefix}:{invoiceId}";
```

> Severity for plan review: **WARN**.
