# Data transfer objects

Use explicitly typed transfer objects at serialization boundaries; use native types for ordinary in-process work.

A serialized payload is a contract that can outlive the call. A named type keeps that contract discoverable without adding wrappers to every in-process
operation.

**Rules:**

- Use typed request, response, message, and integration contracts when data crosses a serialization boundary.
- Preserve the required wire format and validation rules when changing an external contract's C# representation.
- Use native C# types for in-process work, including module calls; published values must respect [module isolation](./module-isolation.md).
- Express transfer shapes with typed records or properties rather than loosely keyed maps or constructors that only copy parameters.
- Keep a constructor when it performs real work such as validation or normalization.
- Do not widen a boundary type to an untyped map; see [strong typing](./strong-typing.md).

**Example:** A serialized request can use `public record RouteRequest(string Path);`. When mapping a GitHub response to an internal value, the
[closing issue reader](../../../src/LaraSharp.Tools/PullRequestGate/ClosingIssueReader.cs) keeps just the owner, repository, and issue number in `ClosingIssue`.
That internal record can change independently of GitHub's response format.

> Severity for plan review: **WARN**.
