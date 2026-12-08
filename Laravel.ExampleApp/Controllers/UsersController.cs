namespace Laravel.ExampleApp.Controllers;

public sealed class UsersController
{
    public IResult Show(int id) => Results.Ok(new { id });
}
