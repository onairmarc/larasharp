using LaraSharp.Auth;
using LaraSharp.Auth.Access;
using LaraSharp.ExampleApp.Models;

namespace LaraSharp.ExampleApp.Policies;

public sealed class WidgetPolicy : Policy<User, Widget>
{
    public AuthorizationResponse ViewAsync(User user, Widget widget)
        => widget.Quantity > 0
            ? AuthorizationResponse.Allow()
            : AuthorizationResponse.DenyAsNotFound();
}
