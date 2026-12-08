# Example app

This small ASP.NET Core application exercises the application builder, native route groups, and generated service registrations.

From the repository root, run:

```sh
dotnet run --project Laravel.ExampleApp
```

The `Laravel.ExampleApp` launch profile starts the app at `http://localhost:5180` in the Development environment. Select the profile in an IDE or run the command
above. Open the home page, visit `http://localhost:5180/api/hello`, or visit `http://localhost:5180/api/users/42` for the service response.
The app needs no database or additional configuration.
The API route definition uses a native route group under `/api`. `app.Routes.Group("/api").WithMiddleware<ExampleMiddleware1>()` applies host middleware to
requests under that path, including unmatched paths; it does not select endpoints by native group membership.
The example chains four middleware types in registration order. The analyzer generates scoped registrations for those types and the
`[Laravel.Controller]`-marked `UsersController`. The app selects their assembly
through `WithRoutes<ApiRoutes>()`. The handler receives the service and route parameter through native binding. Middleware and handler failures reach the ASP.NET
Core request boundary.
