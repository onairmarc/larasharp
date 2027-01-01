# Documentation

Update documentation alongside the behavior, contracts, and terminology it describes.

Accurate human and agent guidance makes changes safer and keeps architectural decisions discoverable.

**Rules:**

- Update affected documentation in the same change. Keep architecture and rationale in documentation; see [code comments](./code-comments.md).
- Use module `AGENTS.md` files as routing indexes and module `README.md` files as documentation indexes. Whenever you change a module, review its documentation
  index and correct any guidance the change makes inaccurate.
- Keep contributor-facing contracts and project setup in `src/<project>/README.md`. For test setup, link to [testing](./testing.md) and the relevant suite under `tests/`.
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

## Public documentation

Write for developers building applications and packages with LaraSharp. Use Laravel’s [routing](https://laravel.com/docs/13.x/routing) and
[validation](https://laravel.com/docs/13.x/validation) guides as models for tone and pacing. Verify behavior against LaraSharp’s public APIs and examples.

### Where pages belong

- Keep publishable pages in `docs/public/`. Use `index.md` as the entry point. Keep agent instructions, contributor notes, and plans outside this directory.
- Group pages by what readers want to do. For example, use `getting-started/installation.md`, `basics/routing.md`, or `database/migrations.md`.
  Use short, lowercase names with hyphens. Create a category when it has content.
- Extend the existing topic for related tasks. For example, explain route parameters and route groups under routing. Give a task its own page when readers
  can follow it independently. Link to related pages with relative Markdown links so Docusaurus can check them.
- Order topics from first use to advanced techniques. Put the common path first, then variations, troubleshooting, and detailed reference material as needed.

### How to teach a feature

Address the reader as “you.” Write like a colleague walking them through their first implementation. Use short paragraphs, explain new terms as they appear,
and assume no prior Laravel or PHP experience. Keep the focus on what the reader can accomplish.

1. Open with a concrete goal and when it helps. For example, “To greet a visitor by name, add a parameter to your route.” State any required setup.
2. Show the smallest working example early. Name the file to edit, include required imports and registration steps, and use `csharp` fences for idiomatic C#.
3. Show how to try it and what to expect. For a route, give the request URL and expected response. Explain why the example works in terms of the reader’s code.
4. Build on the same example as the task grows. Explain when to choose each option and put important defaults, limits, or recovery steps beside the affected code.
   Link to the next useful task.

Use LaraSharp names and conventions throughout. Mention a PHP difference only when it helps readers avoid a mistake. Describe features available today.
Keep implementation history, design rationale for maintainers, and planned capabilities in internal guides.

Check examples against the example app or package and run the steps that demonstrate the result. From `site_docs/`, run `bun run build` to check that pages
render and links resolve. The site build does not compile C# snippets.

**Example:** A new public route registration contract updates the public routing page, the [library guide](../../../src/LaraSharp/README.md), and
[routing tests](../../../tests/LaraSharp.Tests/Routing/) together. If the example app demonstrates it, check the example and its guide in the same change.

> Severity for plan review: **BLOCK**.
