using Microsoft.AspNetCore.Mvc;

namespace Laravel.ExampleApp.Controllers;

[ApiController]
public sealed class UsersController : ControllerBase
{
    public IActionResult Show(int id) => Ok(new { id });
}