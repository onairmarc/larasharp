using LaraSharp.Auth;
using LaraSharp.Auth.Access;
using LaraSharp.ExampleApp.Models;

namespace LaraSharp.ExampleApp.Policies;

public sealed class WidgetPolicy : Policy<IPrincipalIdentity, Widget>
{
    public AuthorizationResponse ViewAsync(IPrincipalIdentity identity, Widget widget)
        => widget.Quantity > 0
            ? AuthorizationResponse.Allow()
            : AuthorizationResponse.DenyAsNotFound();
}
