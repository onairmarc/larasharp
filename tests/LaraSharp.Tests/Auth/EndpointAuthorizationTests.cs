using System.Net;
using LaraSharp.Auth;
using LaraSharp.Auth.Access;
using LaraSharp.Auth.RBAC;
using LaraSharp.Routing;
using LaraSharp.Tests.TestSupport;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace LaraSharp.Tests.Auth;

public sealed class EndpointAuthorizationTests
{
    [Theory]
    [InlineData(false, HttpStatusCode.Forbidden)]
    [InlineData(true, HttpStatusCode.NotFound)]
    public async Task RequireCan_NamedGateDenies_PreservesDenialStatus(bool hide, HttpStatusCode expected)
    {
        await using var host = await BrowserAuthHost.StartAsync(configureRoutes: builder => builder
            .WithAuthorization(options => options.AddGate("reports.view", _ =>
                hide ? AuthorizationResponse.DenyAsNotFound() : AuthorizationResponse.Deny()))
            .WithRoutes<ProtectedRoutes>());
        using var login = await host.LoginAsync();
        login.EnsureSuccessStatusCode();

        using var response = await host.SendAsync("/reports");
        Assert.Equal(expected, response.StatusCode);
    }

    [Theory]
    [InlineData("/editor", "reader", "editor")]
    [InlineData("/editor-and-reader", "reader", "editor")]
    [InlineData("/editor-and-reader", "editor", "reader")]
    public async Task RoleRequirements_MissingRole_DenyUntilAssigned(string path, string existingRole, string missingRole)
    {
        await using var host = await BrowserAuthHost.StartAsync(configureRoutes: builder => builder.WithRBAC().WithRoutes<ProtectedRoutes>());
        using var login = await host.LoginAsync();
        login.EnsureSuccessStatusCode();
        await using var scope = host.Services.CreateAsyncScope();
        var access = scope.ServiceProvider.GetRequiredService<IRBAC<User>>().ForUser(new User { Id = 1 });
        await access.AssignRoleAsync(existingRole);

        using var denied = await host.SendAsync(path);
        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);

        await access.AssignRoleAsync(missingRole);
        using var allowed = await host.SendAsync(path);
        Assert.Equal(HttpStatusCode.OK, allowed.StatusCode);
    }

    [Fact]
    public async Task RequireAnyPermission_NoMatchingPermission_DeniesUntilSecondPermissionGranted()
    {
        await using var host = await BrowserAuthHost.StartAsync(configureRoutes: builder => builder.WithRBAC().WithRoutes<ProtectedRoutes>());
        using var login = await host.LoginAsync();
        login.EnsureSuccessStatusCode();
        using var denied = await host.SendAsync("/preview");
        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);

        await using var scope = host.Services.CreateAsyncScope();
        var access = scope.ServiceProvider.GetRequiredService<IRBAC<User>>().ForUser(new User { Id = 1 });
        await access.GivePermissionAsync("reports.read");
        using var allowed = await host.SendAsync("/preview");
        Assert.Equal(HttpStatusCode.OK, allowed.StatusCode);
    }

    [Fact]
    public async Task RoleAndPermissionRequirements_InvalidNames_ThrowDuringRegistration()
    {
        await using var app = await Application.Configure([]).BuildAsync();
        var endpoint = app.Routes.Get("/reports", () => "reports");

        Assert.Throws<ArgumentException>(() => endpoint.RequireRole(default));
        Assert.Throws<ArgumentNullException>(() => endpoint.RequireAllRoles(null!));
        Assert.Throws<ArgumentException>(() => endpoint.RequireAllRoles());
        Assert.Throws<ArgumentException>(() => endpoint.RequireAllRoles("reader", default));
        Assert.Throws<ArgumentNullException>(() => endpoint.RequireAnyPermission(null!));
        Assert.Throws<ArgumentException>(() => endpoint.RequireAnyPermission());
        Assert.Throws<ArgumentException>(() => endpoint.RequireAnyPermission("reports.read", default));
    }

    public sealed class ProtectedRoutes : IRouteDefinition
    {
        public void Map(Router routes)
        {
            routes.Get("/reports", () => "reports").RequireApiAuth().RequireCan("reports.view");
            routes.Get("/editor", () => "editor").RequireApiAuth().RequireRole("editor");
            routes.Get("/editor-and-reader", () => "both").RequireApiAuth().RequireAllRoles("reader", "editor");
            routes.Get("/preview", () => "preview").RequireApiAuth().RequireAnyPermission("reports.edit", "reports.read");
        }
    }
}
