using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Infrastructure;
using Microsoft.AspNetCore.Http;

namespace LaraSharp.Auth;

// Contribute requirements through endpoint metadata so ASP.NET Core still applies the application's default policy.
internal sealed class ApiAuthorization(Func<HttpContext, bool> allows) : AuthorizeAttribute, IAuthorizationRequirementData
{
    public IEnumerable<IAuthorizationRequirement> GetRequirements()
    {
        yield return new AssertionRequirement(context =>
            context.Resource is HttpContext request && ReferenceEquals(context.User, request.User) && allows(request));
    }
}
