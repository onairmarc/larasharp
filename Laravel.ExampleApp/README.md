# Example app

This small ASP.NET Core application exercises the application builder, native route groups, and generated service registrations.
`Program.cs` explicitly selects `ExampleServiceProvider`, which registers the greeting used by `/api/hello`. Installing a package alone does not register
its provider, and automatic provider discovery is not implemented. See the [library guide](../Laravel/README.md) for lifecycle and ordering rules.
It also selects `ExamplePackageServiceProvider` from the separate [example package](../Laravel.ExamplePackage/README.md). That provider registers its
own service and the `/example-package/hello` route; the app does not register the package's route directly.

From the repository root, run:

```sh
dotnet run --project Laravel.ExampleApp
```

The `Laravel.ExampleApp` launch profile starts the app at `http://localhost:5180` in the Development environment. Select the profile in an IDE or run the command
above. Open the home page, visit `http://localhost:5180/api/hello`, or visit `http://localhost:5180/api/users/42` for the service response.
The app needs no database or additional configuration.
The bootstrap mounts `ApiRoutes` with `WithRoutes<ApiRoutes>(prefix: "/api")`; its routes use relative paths. The prefix defaults to `""`, is explicit startup
configuration, and is not hot-reloaded. It does not imply API middleware, statelessness, or authentication. Its callback group's explicitly configured middleware
runs only on selected group members, not unrelated routes, 404s, or 405s.
Move routes into a callback when migrating from prefix-wide middleware; use the native host pipeline when all requests under a path need middleware.
Native authorization can run before endpoint middleware, so endpoint middleware cannot establish identity for native authorization.
The example chains four middleware types in registration order. The analyzer generates scoped registrations for those types and the
`[Laravel.Http.Controller]`-marked `UsersController`. The app selects their assembly
through `WithRoutes<ApiRoutes>(prefix: "/api")`. The handler receives the service and route parameter through native binding. Middleware and handler failures reach the
ASP.NET
Core request boundary.
