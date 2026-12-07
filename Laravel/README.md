# Laravel library

The library provides Laravel-inspired application setup while retaining native ASP.NET Core hosting and routing.

## Structure

| Component | Source | Role |
| --- | --- | --- |
| Application builder | `Application.cs` | Configures the host, registers routes, and builds the native application |
| Route definitions | `Routing/RouteDefinitions.cs` | Defines, registers, and maps endpoint groups |
| Project | `Laravel.csproj` | Declares the target framework and ASP.NET Core reference |

## Running and testing

Use the build and test commands in the [root README](../README.md). The library is not a standalone application.

See [agent guidance](AGENTS.md) for the host boundary and implementation invariants.
