using LaraSharp.Auth;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;

namespace LaraSharp.Testing;

public static class ApiTokenTesting
{
    /// <summary>Sets the identity on a test request without issuing a credential. Use a scoped request service provider.</summary>
    public static async Task ActingAsAsync<TUser>(this HttpContext context, TUser user, params string[] abilities)
        where TUser : Authenticatable
    {
        var signIn = context.RequestServices.GetRequiredService<SignInManager<TUser>>();
        signIn.Context = context;
        var token = new PersonalAccessToken { UserId = user.Id, Abilities = Array.AsReadOnly(abilities.ToArray()) };
        var identity = await ApiIdentity.CreateAsync(signIn, user)
            ?? throw new InvalidOperationException("The claims factory must return a single authenticated identity.");
        context.User = new ApiIdentity(signIn.Options.ClaimsIdentity.UserIdClaimType, token).Bind(context, identity);
    }
}
