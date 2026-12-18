# LaraSharp GitHub tooling

This MIT-licensed tool is for CI use. The commands are `issue triage`, `issue assignment`, `pr`, `merge`, and `release-sync`. They port policy from
[flock's pinned GitHub tooling](https://github.com/flock-php/flock/tree/c01360d500d664e0e476ef734f767b1d2a6913d8/tools/github). No workflow invokes these commands or
grants them permissions.

Set `GITHUB_REPOSITORY` to `owner/repository` and `GITHUB_TOKEN` to a nonempty token. Commands other than `release-sync` also require `GITHUB_EVENT_PATH` to point to a
readable GitHub event JSON file. Optionally set `GITHUB_API_URL` to an absolute HTTP or HTTPS API address; it defaults to `https://api.github.com`. The enterprise path
prefix is preserved.

The triage command handles opened issues. It reads the current issue and author permission before adding platform labels in form order, followed by `needs triage`
for authors who do not qualify for the upstream bypass. An issue that no longer exists is ignored. Failed reads or writes stop the command; inspect the issue's current
labels before retrying because earlier writes may have succeeded.

The assignment command handles `assigned` issue events with an issue number. It reads the current issue and claim comments before changing labels. When the issue has an
assignee, it removes `help wanted`. It removes `claimed` only if recorded claims exist and none of their authors are currently assigned. It keeps
`claimed` when no claims exist or an author remains assigned. A missing issue or label is a no-op.

Claims count only when authored by `github-actions[bot]` and begin with `<!-- pr-gate:claim pr=NUMBER author=USERNAME -->`, followed by a newline or the end of the
comment. The pull request number must be nonzero. Other comments and markers do not count. The command reads all claim pages before writing and rejects repeated or
cross-origin page links.

If a label removal fails, earlier removals remain in place. Inspect the current labels and rerun the command; it reads the live issue again before continuing.

The `pr` command reads claim records and live issue state before applying gate or stale-claim changes. It releases stale claims before the gate, then checks again after
the gate decision. It preserves human-owned assignments and other qualifying claims. An open PR targeting `main` can claim an approved linked issue: the command records
bot markers on the PR and issue, assigns the author when needed, and updates `claimed` and `help wanted` labels. A failed read prevents all writes; a failed write stops
later writes. Earlier writes remain in place, and a retry reads the live state again.

The contribution gate closes untrusted PRs that target a branch other than `main` or lack an approved linked issue. Changes limited to `docs/` or `lang/` are exempt from
the linked-issue requirement, including both paths of a rename. A body edit can reopen a gate-closed PR when it qualifies. Bot gate comments carry
`<!-- pr-gate:closed -->`; before closing, the tool reuses a matching comment only when it follows the latest close or reopen event. Equal timestamps do not qualify. This
avoids duplicate comments when a close fails and the command is retried.

Claim records on PRs start with `<!-- pr-gate:claim issue=REPOSITORY#NUMBER author=USERNAME -->`. The bot also records the issue-side claim marker described above. When
an open PR targeting `main` has a same-repository claim with a milestone, the tool sets that milestone on the PR before removing it from the issue. It retries issue
milestone removal up to three times, with three seconds between attempts. A failed removal leaves the PR milestone in place for the next run.

The `merge` command reads a merge-group event with a queue head ref and nonempty head SHA. It accepts entries queued by a repository admin or maintainer. Otherwise, it
reads all matching workflow-run and comment pages, posts a rejection comment, cancels other active matching runs, and exits nonzero. Set `GITHUB_RUN_ID` to exclude the
current run from cancellation; an absent or invalid value is treated as zero.

Rejection comments include `<!-- merge-queue:rejected pr=NUMBER head=SHA enqueuer=LOGIN -->`. The command reuses a matching comment only when authored by
`github-actions[bot]`. A failed run may already have posted the comment or canceled some runs. Rerun the command to read current runs and comments, reuse the matching
marker, and cancel remaining eligible runs. A different head SHA produces a new comment.

Run `release-sync <pr-number> <milestone-number>` with positive numbers to assign an open milestone to an open release PR and matching merged runtime PRs. The release
notes must contain a same-repository comparison link and full commit SHA links. The comparison base must be an ancestor of the release PR's base commit. The command reads
all pages before writing; a read failure leaves milestones unchanged.

Runtime paths begin with `Laravel/` or `Laravel.Generators/`, excluding test directories and files ending in `Tests.cs`. Both current and previous paths count for a
rename. Changes limited to documentation, examples, tests, tools, or CI are excluded. The command sets the release PR first, then distinct matching runtime PRs in numeric
order. It replaces a different milestone on selected PRs and leaves other issues and PRs unchanged.

Unmatched release-note commits cause a nonzero exit after matching writes succeed. A write failure stops later writes but leaves earlier writes in place. Inspect the
milestones and rerun after correcting the failure; the command reads live state and skips PRs already assigned to the target milestone.

Issue writes need issues write permission; pull request policy writes need pull-requests write permission. Merge cancellation also needs actions write permission. This
project grants none of these permissions. Treat the token and event file as sensitive. The owned Octokit transport rejects requests and redirects to a different scheme,
host, or port before sending credentials, and limits redirects to three hops. Logs omit tokens and event bodies.
Release synchronization needs repository metadata and pull request read access, plus issues write permission for milestone updates.

The tool is a separate non-packable executable in `Laravel.sln`. The framework project does not reference it, and it is not included in framework binaries or packages. It
uses an explicit Octokit connection rather than the default redirect adapter.

Build and run focused tests from the repository root:

```sh
dotnet build tools/LaraSharp.Tools/LaraSharp.Tools.csproj
dotnet test Laravel.Tests/Laravel.Tests.csproj --filter FullyQualifiedName~GitHubIssueAssignmentTests
dotnet test Laravel.Tests/Laravel.Tests.csproj --filter FullyQualifiedName~GitHubIssueTriageTests
```
