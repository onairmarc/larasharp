# Input validation

Validate externally supplied data once at the boundary where it enters.

A named validation surface keeps rules and messages together and gives downstream code a clear typed contract.

**Rules:**

- Give each external entry point a named validation surface that owns its rules and messages.
- Pass validated, typed input to handlers rather than scattering validation throughout them.
- Check authorization at the boundary before work starts.
- Treat client-side validation as a convenience; server-side rejection remains authoritative.

**Example:** Validate an external route request in its boundary validator before passing a typed request to the handler.

> Severity for plan review: **WARN**.
