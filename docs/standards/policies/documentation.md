# Documentation

Update documentation alongside the behavior, contracts, and terminology it describes.

Accurate human and agent guidance makes changes safer and keeps architectural decisions discoverable.

**Rules:**

- Update affected documentation in the same change. Keep architecture and rationale in documentation; see [code comments](./code-comments.md).
- Use module `AGENTS.md` files as routing indexes and module `README.md` files as documentation indexes. Whenever you change a module, review its documentation
  index and correct any guidance the change makes inaccurate.
- Do not create or reorganize module technical-reference layouts without explicit permission; offer concrete layout choices before making that change.
- Update technical references when public signatures, events, contracts, or workflows change.
- Give each new module an `AGENTS.md` and `README.md` and link them from the root.
- Add or amend policies in individual files and update the [policy index](../policies.md).
- Add project-specific terms and acronyms to the [glossary](../glossary.md).
- Do not create architecture decision records (ADRs). Preserve existing decision documents and record current architectural guidance in the relevant maintained
  documentation.

**Example:** A new public route registration contract updates the library documentation and tests in the same change.

> Severity for plan review: **BLOCK**.
