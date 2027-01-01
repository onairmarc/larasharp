using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Infrastructure;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace LaraSharp.Auth;

// Contribute requirements through endpoint metadata so ASP.NET Core still applies the application's default policy.
internal sealed class EndpointAuthorization(Func<HttpContext, Task<bool>> allows) : AuthorizeAttribute, IAuthorizationRequirementData
{
    internal EndpointAuthorization(Func<HttpContext, bool> allows) : this(context => Task.FromResult(allows(context)))
    {
    }

    private static bool SignedIn(HttpContext context)
        => context.RequestServices.GetService<RequestIdentity>()?.SignedIn() == true;

    internal static EndpointAuthorization ForIdentity()
        => new(SignedIn);

    internal static EndpointAuthorization ForIdentity<TService>(Func<TService, Task<bool>> check) where TService : class
        => new(context => SignedIn(context)
            ? check(context.RequestServices.GetRequiredService<TService>())
            : Task.FromResult(false));

    public IEnumerable<IAuthorizationRequirement> GetRequirements()
    {
        yield return new AssertionRequirement(context =>
            context.Resource is HttpContext request && ReferenceEquals(context.User, request.User)
                ? allows(request)
                : Task.FromResult(false));
    }
}

internal sealed record RequestIdentity(Func<bool> SignedIn, string AuthenticatedPath);