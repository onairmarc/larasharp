using System.Net;
using System.Security.Claims;
using LaraSharp.Auth;
using LaraSharp.Auth.Access;
using LaraSharp.Routing;
using LaraSharp.Tests.TestSupport;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace LaraSharp.Tests.Auth;

public sealed class TokenAbilityTests
{
    [Theory]
    [InlineData(false, HttpStatusCode.OK)]
    [InlineData(true, HttpStatusCode.Forbidden)]
    public async Task RequireApiToken_ClonedIdentity_RequiresSingleAuthenticatedUser(bool mixed, HttpStatusCode expected)
    {
        await using var host = await BrowserAuthHost.StartAsync(configureRoutes: builder =>
        {
            builder.NativeBuilder.Services.AddSingleton<IClaimsTransformation>(new CloneIdentity(mixed));
            builder.WithApiTokens().WithRoutes<AbilityRoutes>();
        });
        await using var scope = host.Services.CreateAsyncScope();
        var tokens = scope.ServiceProvider.GetRequiredService<ApiTokens<User>>();
        var token = await tokens.CreateTokenAsync(new User { Id = 1 }, "phone", ["read", "write"], cancellationToken: TestContext.Current.CancellationToken);

        using var response = await host.SendBearerAsync("/publish", token.PlainTextToken);

        Assert.Equal(expected, response.StatusCode);
    }

    [Theory]
    [InlineData("/manage")]
    [InlineData("/other/public")]
    public async Task Authorization_OtherScheme_CannotSupplyPermissionOrUseGuestPolicy(string path)
    {
        await using var host = await BrowserAuthHost.StartAsync(configureRoutes: builder =>
        {
            builder.NativeBuilder.Services.AddAuthentication().AddCookie("Other", options =>
                options.Events.OnRedirectToAccessDenied = context =>
                {
                    context.Response.StatusCode = StatusCodes.Status403Forbidden;

                    return Task.CompletedTask;
                });
            builder.WithApiTokens().WithAuthorization(options => options.AddPolicy<string, GuestPolicy>()).WithRoutes<MixedRoutes>();
        });
        using var login = await host.LoginAsync();
        login.EnsureSuccessStatusCode();
        using var other = await host.SendAsync("/other-login");
        other.EnsureSuccessStatusCode();

        using var response = await host.SendAsync(path);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    private sealed class GuestPolicy
    {
        public bool View(User? user, string page) => user is null && page == "public";
    }

    private static ClaimsIdentity OtherUser()
        => new([new Claim(ClaimTypes.NameIdentifier, "2"), new Claim("permission", "manage")], "Other");

    private sealed class CloneIdentity(bool mixed) : IClaimsTransformation
    {
        public Task<ClaimsPrincipal> TransformAsync(ClaimsPrincipal principal)
        {
            var clone = new ClaimsPrincipal(principal.Identities.Select(identity => identity.Clone()));

            if (mixed)
            {
                clone.AddIdentity(OtherUser());
            }

            return Task.FromResult(clone);
        }
    }

    public sealed class MixedRoutes : IRouteDefinition
    {
        public void Map(Router routes)
        {
            routes.Get("/other-login", (HttpContext context) => context.SignInAsync("Other", new ClaimsPrincipal(OtherUser())));
            routes.Get("/other/{page}", (string page) => page)
                .RequireAuthorization(new AuthorizeAttribute { AuthenticationSchemes = "Other" })
                .RequireCan<string>(Ability.View, "page");
            routes.Get("/manage", () => "manage")
                .RequireAuthorization(new AuthorizeAttribute { AuthenticationSchemes = "Other" })
                .RequireApiAuth()
                .RequireAuthorization(policy => policy.RequireClaim("permission", "manage"));
        }
    }

    [Theory]
    [InlineData("/documents", "read", HttpStatusCode.OK)]
    [InlineData("/documents", "write", HttpStatusCode.OK)]
    [InlineData("/documents", "delete", HttpStatusCode.Forbidden)]
    [InlineData("/documents/delete", "delete", HttpStatusCode.Forbidden)]
    [InlineData("/documents/delete", "read", HttpStatusCode.Forbidden)]
    [InlineData("/documents/delete", "read", HttpStatusCode.OK, "delete")]
    [InlineData("/publish", "read", HttpStatusCode.Forbidden)]
    [InlineData("/publish", "write", HttpStatusCode.Forbidden)]
    [InlineData("/publish", "read", HttpStatusCode.OK, "write")]
    [InlineData("/publish", "*", HttpStatusCode.OK)]
    public async Task Token_MustMeetGroupAndRouteRequirements(string path, string ability, HttpStatusCode expected, string? secondAbility = null)
    {
        await using var host = await BrowserAuthHost.StartAsync(configureRoutes: builder => builder.WithApiTokens().WithRoutes<AbilityRoutes>());
        await using var scope = host.Services.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<User>>();
        var user = await users.FindByIdAsync("1");
        Assert.NotNull(user);
        var tokens = scope.ServiceProvider.GetRequiredService<ApiTokens<User>>();
        var token = await tokens.CreateTokenAsync(user, "phone", abilities: secondAbility is null ? [ability] : [ability, secondAbility],
            cancellationToken: TestContext.Current.CancellationToken);

        using var response = await host.SendBearerAsync(path, token.PlainTextToken);

        Assert.Equal(expected, response.StatusCode);
    }

    [Theory]
    [InlineData("/documents", false, HttpStatusCode.Unauthorized)]
    [InlineData("/publish", false, HttpStatusCode.Unauthorized)]
    [InlineData("/standalone", false, HttpStatusCode.Unauthorized)]
    [InlineData("/documents/delete", true, HttpStatusCode.OK)]
    [InlineData("/publish", true, HttpStatusCode.Unauthorized)]
    [InlineData("/other-user", true, HttpStatusCode.NoContent)]
    public async Task AbilityChecks_RespectAuthenticationAndPrincipal(string path, bool signIn, HttpStatusCode expected)
    {
        await using var host = await BrowserAuthHost.StartAsync(loginPath: null, configureRoutes: builder => builder.WithApiTokens().WithRoutes<AbilityRoutes>());

        if (signIn)
        {
            using var login = await host.LoginAsync();
            login.EnsureSuccessStatusCode();
        }

        using var response = await host.SendAsync(path);

        Assert.Equal(expected, response.StatusCode);
    }

    public sealed class AbilityRoutes : IRouteDefinition
    {
        public void Map(Router routes)
        {
            routes.Prefix("/documents").Group(group =>
            {
                group.Get("/", () => "list");
                group.Get("/delete", () => "delete").RequireAbilities("delete");
            }).RequireApiAuth().RequireAnyAbility("read", "write");

            routes.Get("/publish", () => "publish").RequireAbilities("read", "write").RequireApiToken();
            routes.Get("/standalone", () => "private").RequireAnyAbility("read");
            routes.Get("/other-user", async (HttpContext context, IAuthorizationService authorization) =>
            {
                var requirement = context.GetEndpoint()!.Metadata.GetMetadata<IAuthorizationRequirementData>()!;
                var other = new ClaimsPrincipal(new ClaimsIdentity("Other"));
                var result = await authorization.AuthorizeAsync(other, context, requirement.GetRequirements());

                return result.Succeeded ? Results.Ok() : Results.NoContent();
            }).RequireAbilities("read");
        }
    }
}
