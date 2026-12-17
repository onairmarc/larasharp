using Laravel.Http;

namespace Laravel.ExampleApp.Http.Controllers;

[Controller]
public sealed class UsersController
{
    public IResult Show(int id)
        => Results.Ok(new { id });
}