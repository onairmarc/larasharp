# Planning directory

Plans are working material for implementation, not durable feature documentation.

- Each plan must identify the permanent documentation updates that ship with its implementation. Do not create ADR documents.
- Do not link durable documentation or code comments to a feature plan.
- After a plan is implemented and verified, remove its feature directory in the same change as the implementation and durable documentation.
- Keep the plan index in `_index.md` synchronized with active plans: add new plans, update status, and remove completed plans.
- Maintain a recommended implementation order based on dependencies, value, and readiness.
- Resync remaining active plans after an implementation changes the code they describe.

Keep architectural guidance in the relevant project documentation and standards in [`docs/standards/`](../standards/).
