# GitHub tooling guidance

Read the [tool guide](README.md), [root guidance](../../AGENTS.md), and relevant repository policies before changing this tool.

Keep the tool out of framework binaries and packages. Preserve the configured GitHub API origin across every authenticated request and redirect. Never log tokens or event
bodies. Run focused child-process tests against loopback endpoints, not production GitHub.
