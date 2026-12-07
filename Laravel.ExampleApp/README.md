# Example app

This small ASP.NET Core application exercises the framework's application builder and web and API route definitions. It uses native ASP.NET Core endpoint APIs.

From the repository root, run:

```sh
dotnet run --project Laravel.ExampleApp
```

The `Laravel.ExampleApp` launch profile starts the app at `http://localhost:5180` in the Development environment. Select the profile in an IDE or run the command
above. Open the home page or visit `http://localhost:5180/api/hello` for the JSON response. The app needs no database or additional configuration.
