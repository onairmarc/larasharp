using LaraSharp.Auth.Access;
using LaraSharp.Auth.RBAC;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Infrastructure;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace LaraSharp.Auth;

// Contribute requirements through endpoint metadata so ASP.NET Core still applies the application's default policy.
internal sealed class EndpointAuthorization(Func<HttpContext, Task<bool>> allows) : AuthorizeAttribute, IAuthorizationRequirementData
{
    internal EndpointAuthorization(Func<HttpContext, bool> allows) : this(context => Task.FromResult(allows(context))) { }

    internal static EndpointAuthorization ForUser(Func<RequestAccess, Task<bool>> check)
        => new(context => context.RequestServices.GetService<RequestAccess>() is { } access && access.SignedIn()
            ? check(access)
            : Task.FromResult(false));

    public IEnumerable<IAuthorizationRequirement> GetRequirements()
    {
        yield return new AssertionRequirement(context =>
            context.Resource is HttpContext request && ReferenceEquals(context.User, request.User)
                ? allows(request)
                : Task.FromResult(false));
    }
}

internal sealed record RequestAccess(Func<bool> SignedIn, Func<IGate> Gate, Func<IAccess> Grants);
