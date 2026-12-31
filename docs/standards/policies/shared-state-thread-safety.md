# Thread safety for shared C# state

When callers can access the same instance concurrently and at least one can write, use a .NET type or operation that protects the whole required update.

Thread-safe collections protect their own operations, but a sequence of operations or a change to objects they contain may still need synchronization. See
Microsoft's [.NET guidance on thread-safe collections](https://learn.microsoft.com/en-us/dotnet/standard/collections/thread-safe/).

**Rules:**

- Trace ownership and overlap, including callbacks that capture local variables. Keep ordinary collections for sequential access or safely published read-only
  data. Sequential access can span `await`; an `async` method or a field declaration alone does not establish concurrent access.
- Prefer a built-in operation that matches the contract: `Interlocked.Increment` for a shared counter, `ConcurrentDictionary<TKey, TValue>.TryAdd` to insert only
  if absent, `ConcurrentQueue<T>` for first-in, first-out access, or `ConcurrentBag<T>` for unordered items that may include duplicates.
- In the code you change, check every use of the state and its lock. If a built-in operation preserves all callers' ordering, indexing, enumeration, and
  coordination requirements, use it and remove the redundant lock. Leave unrelated collections and public contracts alone.
- Use explicit synchronization when a collection cannot protect the whole invariant, such as checking capacity and adding an item atomically.

**Example:** Suppose parallel workers append matching IDs to a private `List<int>` and the lock protects only `Add`. If the caller needs every match, including
duplicates, sorted after all workers finish, replace the list and lock with a `ConcurrentBag<int>`:

```csharp
var matches = new ConcurrentBag<int>();
Parallel.ForEach(ids, id =>
{
    if (IsMatch(id))
    {
        matches.Add(id);
    }
});

return matches.OrderBy(id => id).ToList();
```

Keep ordered storage and appropriate synchronization when callers depend on insertion order or positional access.

For a single transfer of ownership, see [ExampleDbContext](../../../src/LaraSharp.ExampleApp/Database/ExampleDbContext.cs). Both disposal paths call
`DisposeDesignTimeAsync`. Only the caller that receives the resources from `Interlocked.Exchange(ref _designTime, null)` disposes them.

> Severity for plan review: **BLOCK**.
