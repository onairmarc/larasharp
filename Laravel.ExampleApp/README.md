# Example app

This small ASP.NET Core application exercises the application builder, native route groups, and an explicitly registered service.

From the repository root, run:

```sh
dotnet run --project Laravel.ExampleApp
```

The `Laravel.ExampleApp` launch profile starts the app at `http://localhost:5180` in the Development environment. Select the profile in an IDE or run the command
above. Open the home page, visit `http://localhost:5180/api/hello`, or visit `http://localhost:5180/api/users/42` for the service response.
The app needs no database or additional configuration.
The API route definition uses a native route group under `/api`. `app.Routes.Group("/api").Middleware<ExampleMiddleware>()` applies host middleware to
requests under that path, including unmatched paths; it does not select endpoints by native group membership.
`Program.cs` registers the middleware and `UsersController` as scoped services through `NativeBuilder.Services`. The handler receives the service and route
parameter through native binding. Middleware and handler failures reach the ASP.NET Core request boundary.
