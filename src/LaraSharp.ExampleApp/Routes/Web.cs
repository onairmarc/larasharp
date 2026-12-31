using LaraSharp.Routing;

namespace LaraSharp.ExampleApp.Routes;

public sealed class WebRoutes : IRouteDefinition
{
    public void Map(Router routes)
    {
        routes.Get("/", () => Results.Content(
                """
                <!doctype html>
                <html lang="en">
                <head><meta charset="utf-8"><title>Laravel for C#</title></head>
                <body>
                    <main>
                        <h1>Laravel for C#</h1>
                        <p>A small application using Laravel-inspired route definitions and ASP.NET Core.</p>
                        <p>Visit <a href="/api/hello">the example API</a>.</p>
                        <p><a href="/profile">View your profile</a></p>
                    </main>
                </body>
                </html>
                """, "text/html"))
            .WithName("home");
    }
}
