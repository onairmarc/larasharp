# Example app

This small ASP.NET Core application exercises the application builder, delegate routes, and a typed MVC controller route.

From the repository root, run:

```sh
dotnet run --project Laravel.ExampleApp
```

The `Laravel.ExampleApp` launch profile starts the app at `http://localhost:5180` in the Development environment. Select the profile in an IDE or run the command
above. Open the home page, visit `http://localhost:5180/api/hello`, or visit `http://localhost:5180/api/users/42` for the typed controller response.
The app needs no database or additional configuration.
The API route definition groups its delegate and typed controller routes under `/api`. It attaches `ExampleMiddleware` to the group after declaring both routes.
`Program.cs` registers the middleware as a scoped service through `NativeBuilder.Services`. The middleware adds an `X-Example` response header after routing
selects an API endpoint; it does not wrap the home route or native endpoints mapped directly on the returned host.

The controller route uses `api.GetAction<UsersController, IActionResult>("/users/{id}", controller => controller.Show(default))`. MVC binds `id`; the expression
identifies the action and is not executed. Middleware or action failures reach the ASP.NET Core request boundary. Middleware needed before routing or
authorization belongs in the native host pipeline.
