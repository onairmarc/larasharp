using LaraSharp.Auth.Access;
using LaraSharp.Auth.RBAC;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace LaraSharp.Auth;

internal sealed class AccessHandler<TUser> : AuthorizationHandler<AccessRequirement> where TUser : Authenticatable
{
    protected override async Task HandleRequirementAsync(AuthorizationHandlerContext context, AccessRequirement requirement)
    {
        if (context.Resource is not HttpContext request || !ReferenceEquals(context.User, request.User))
        {
            return;
        }

        var services = request.RequestServices;
        if (!services.GetRequiredService<Auth<TUser>>().Check())
        {
            return;
        }

        var allowed = requirement switch
        {
            AccessRequirement.Gate gate => await services.GetRequiredService<IGate<TUser>>().AllowsAsync(gate.Ability),
            AccessRequirement.Grants grants => await grants.Check(services.GetRequiredService<IRBAC<TUser>>()),
            _ => false
        };

        if (allowed)
        {
            context.Succeed(requirement);
        }
    }
}
