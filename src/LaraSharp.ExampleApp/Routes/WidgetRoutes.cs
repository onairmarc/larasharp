using LaraSharp.Auth;
using LaraSharp.Auth.Access;
using LaraSharp.ExampleApp.Database;
using LaraSharp.ExampleApp.Models;
using LaraSharp.Routing;

namespace LaraSharp.ExampleApp.Routes;

public sealed class WidgetRoutes : IRouteDefinition
{
    public void Map(Router routes)
    {
        routes.Get("/widgets/{id:long}", ShowAsync)
            .RequireApiAuth()
            .RequireAbilities("widgets:read")
            .RequirePermission("widgets.view");
    }

    private static async Task<IResult> ShowAsync(long id, ExampleDbContext database, IGate<User> gate, CancellationToken cancellationToken)
    {
        var widget = await database.Set<Widget>().FindAsync([id], cancellationToken);
        if (widget is null)
        {
            return Results.NotFound();
        }

        await gate.AuthorizeAsync(Ability.View, widget);

        return Results.Ok(new { widget.Id, widget.Name, widget.Quantity });
    }
}
