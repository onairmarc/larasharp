# Code comments

Keep comments that explain a non-obvious constraint or reason, not comments that narrate code.

Names, types, and control flow describe what code does. Architecture and subsystem explanations belong in documentation where they can be maintained.

**Rules:**

- Keep a comment when removing it would cause a reader to make the wrong change, such as a framework quirk or race constraint.
- Explain why, not what; remove comments that repeat a name or the next statement.
- Move unique architectural or procedural knowledge to [documentation](./documentation.md) before removing a comment that contains it.
- Do not add section banners, ticket references, plan references, or captions for test assertions.
- XML documentation may state a public contract without narrating implementation details.

**Example:** Explain why disposal must happen after a failed mapping operation; do not add `// Dispose the app` above a disposal call.

> Severity for plan review: **BLOCK**.
