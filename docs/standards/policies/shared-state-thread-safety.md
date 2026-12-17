# Thread safety for shared C# state

When callers can access the same instance concurrently and at least one can write, use a .NET type or operation that protects the whole required update.

Thread-safe collections protect their own operations, but a sequence of operations or a change to objects they contain may still need synchronization.

**Rules:**

- Trace ownership and overlap, including callbacks that capture local variables. Keep ordinary collections for sequential access or safely published read-only
  data.
- Prefer a built-in operation that matches the contract, such as `Interlocked.Increment`, `ConcurrentDictionary.TryAdd`, or `ConcurrentQueue<T>`.
- Replace manual synchronization only when the thread-safe type preserves ordering, indexing, enumeration, and coordination with other state.
- Use explicit synchronization when a collection cannot protect the whole invariant, such as checking capacity and adding an item atomically.

**Example:** Parallel workers can add matching IDs to a `ConcurrentBag<int>` when duplicates are valid and the caller sorts the results after all workers
finish. Keep ordered storage and appropriate synchronization when callers depend on insertion order.

> Severity for plan review: **BLOCK**.
