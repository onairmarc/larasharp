# Input validation

Validate externally supplied data once at the boundary where it enters.

A named validation surface keeps rules and messages together and gives downstream code a clear typed contract.

**Rules:**

- Give each external entry point a named validation surface. Keep custom messages in the same file as their rules.
- Cover HTTP requests, command arguments, event files, and external API responses. Reuse an existing validation result when it covers the same input and rules.
- Pass validated, typed input to handlers rather than scattering validation throughout them.
- Check authorization at the boundary before work starts.
- Treat client-side validation as a convenience; server-side rejection remains authoritative.

**Example:** [ValidateCsrfToken](../../../src/LaraSharp/Auth/Middleware/ValidateCsrfToken.cs) reuses the native `IAntiforgeryValidationFeature` result
when ASP.NET Core has already checked an endpoint that requested validation. An invalid result returns HTTP 400 before the next delegate runs.

For GitHub closing issue references, [GitHubOriginHandler](../../../src/LaraSharp.Tools/GitHub/GitHubOriginHandler.cs) checks the first and subsequent
GraphQL pages against `FirstGraphPage` and `NextGraphPage`. Both require a Boolean `pageInfo.hasNextPage`. Checking the JSON before Octokit deserializes it
prevents numeric values from passing as Booleans.

> Severity for plan review: **WARN**.
