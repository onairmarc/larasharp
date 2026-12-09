using Laravel.Routing;

namespace Laravel.ExampleApp.Controllers;

[Controller]
public sealed class UsersController
{
    public IResult Show(int id) => Results.Ok(new { id });
}