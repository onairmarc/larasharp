# Code comments

Keep comments that explain a non-obvious constraint or reason, not comments that narrate code.

Names, types, and control flow describe what code does. Architecture and subsystem explanations belong in documentation where they can be maintained.

**Rules:**

- Keep a comment when removing it would cause a reader to make the wrong change, such as a framework quirk or race constraint.
- Explain why, not what; remove comments that repeat a name or the next statement.
- Move unique architectural or procedural knowledge to [documentation](./documentation.md) before removing a comment that contains it.
- Do not add section banners, ticket references, plan references, or captions for test assertions.
- Use C# types and nullable annotations for type information. Use XML documentation for caller obligations, return guarantees, and exceptions that the signature
  alone cannot express.

**Example:** In [BrowserAuthOptions.Create](../../../src/LaraSharp/Auth/BrowserAuthOptions.cs), the comment explains why the method copies a record:

```csharp
// The caller can retain the mutable options after registration.
return options with { };
```

That constraint matters if someone considers returning the original object. A comment that says “Copy the options” would add nothing.

> Severity for plan review: **BLOCK**.
