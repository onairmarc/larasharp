# Example package agent guidance

Read the [root agent guidance](../../AGENTS.md) first.

Use this package to verify how package authors extend the framework through public APIs. Never define framework types here. The package provider explicitly
registers its services and routes; the application opts in.

Group package code by role under directories such as `Providers/`, `Routes/`, `Models/`, and `Database/Migrations/`. Mirror the path under
`LaraSharp.ExamplePackage`.
