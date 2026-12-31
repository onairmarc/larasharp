# Planning directory

Use `<feature>/plan.md` and its subplans to guide one LaraSharp implementation. Keep this guide and the [plan index](./_index.md) after the work ships.

## During implementation

- Identify the updates that ship with the feature: module guides, [standards](../standards/policies.md), or [glossary entries](../standards/glossary.md). Follow
  the [decision guide](../standards/decisions/README.md) for architectural reasoning. Do not create ADRs.
- Do not link durable documentation or code comments to a feature plan.
- After a plan is implemented and verified, remove its feature directory in the same change as the implementation and durable documentation.

## Keep the index current

- Add new plans as `Not Started`. Update status as work progresses or becomes blocked. Remove completed rows with their feature directories.
- Update the `Order` and `Reason` columns whenever a plan changes. Put dependencies first, then consider value and readiness.
- Resync remaining active plans after an implementation changes the code they describe.
