# Documentation

Update documentation alongside the behavior, contracts, and terminology it describes.

Accurate human and agent guidance makes changes safer and keeps architectural decisions discoverable.

**Rules:**

- Update affected documentation in the same change. Keep architecture and rationale in documentation; see [code comments](./code-comments.md).
- Use module `AGENTS.md` files as routing indexes and module `README.md` files as documentation indexes. Whenever you change a module, review its documentation
  index and correct any guidance the change makes inaccurate.
- Keep project-specific contracts and usage in `src/<project>/README.md`. For test setup, link to [testing](./testing.md) and the relevant suite under `tests/`.
  Keep shared guidance in `docs/standards/`. The [marketing site](../../../site/README.md) has a separate audience.
- Do not create or reorganize module technical-reference layouts without explicit permission. Once approved, use `question` to offer at least three concrete
  layouts, explain their tradeoffs, put the recommended one first, and implement only the selected layout.
- Update technical references when public signatures, events, contracts, or workflows change.
- Give each new module an `AGENTS.md` and `README.md` and link them from the root.
- Add or amend policies in individual files and update the [policy index](../policies.md). Match the severity in both places and update affected shortcuts in the
  [root agent guide](../../../AGENTS.md). Mandatory reading is a separate decision from severity.
- Keep versions in the [technology stack](../technology-stack.md). Use repository-relative paths for commands and links relative to the file for navigation.
- Add project-specific terms and acronyms to the [glossary](../glossary.md).
- Do not create architecture decision records (ADRs). Preserve existing decision documents and record current architectural guidance in the relevant maintained
  documentation. Follow the [decision guide](../decisions/README.md) and [planning lifecycle](../../_planning/README.md).

**Example:** A new public route registration contract updates the [library guide](../../../src/LaraSharp/README.md) and
[routing tests](../../../tests/LaraSharp.Tests/Routing/) together. If the example app demonstrates it, check the example and its guide in the same change.

> Severity for plan review: **BLOCK**.
