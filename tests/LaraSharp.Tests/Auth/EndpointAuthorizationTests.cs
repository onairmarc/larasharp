using System.Net;
using LaraSharp.Auth;
using LaraSharp.Auth.Access;
using LaraSharp.Auth.RBAC;
using LaraSharp.Routing;
using LaraSharp.Tests.TestSupport;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace LaraSharp.Tests.Auth;

public sealed class EndpointAuthorizationTests
{
    [Theory]
    [InlineData(0, null, "System.String")]
    [InlineData(2, null, "Multiple parameters")]
    [InlineData(2, "missing", "missing")]
    public async Task RequireCan_UnresolvedParameter_RejectsEndpoint(int matches, string? name, string expected)
    {
        await using var app = await Application.Configure([]).BuildAsync();
        var endpoint = matches == 0
            ? app.Routes.Get("/compare", (int left, int right) => left == right)
            : app.Routes.Get("/compare", (string left, string right) => left == right);

        if (name is null)
        {
            endpoint.RequireCan<string>(Ability.View);
        }
        else
        {
            endpoint.RequireCan<string>(Ability.View, name);
        }

        var routes = (IEndpointRouteBuilder)app.NativeApp;
        var error = Assert.Throws<InvalidOperationException>(() => routes.DataSources.SelectMany(source => source.Endpoints).ToArray());
        Assert.Contains(expected, error.Message);
    }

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
    public async Task PermissionRequirements_MissingPermission_DenyUntilGranted(string path, string existingRole, string missingRole)
    {
        await using var host = await BrowserAuthHost.StartAsync(configureRoutes: builder => builder.WithRBAC().WithRoutes<ProtectedRoutes>());
        using var login = await host.LoginAsync();
        login.EnsureSuccessStatusCode();
        await using var scope = host.Services.CreateAsyncScope();
        var rbac = scope.ServiceProvider.GetRequiredService<IRBAC>();
        await rbac.ForRole("editor").GivePermissionAsync("reports.edit");
        await rbac.ForRole("reader").GivePermissionAsync("reports.read");
        var access = rbac.For(new User { Id = 1 });
        await access.AssignRoleAsync(existingRole);

        using var denied = await host.SendAsync(path);
        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);

        await access.AssignRoleAsync(missingRole);
        using var allowed = await host.SendAsync(path);
        Assert.Equal(HttpStatusCode.OK, allowed.StatusCode);
    }

    [Theory]
    [InlineData("reports.edit")]
    [InlineData("reports.read")]
    public async Task RequireAnyPermission_NoMatchingPermission_DeniesUntilEitherPermissionGranted(string permission)
    {
        await using var host = await BrowserAuthHost.StartAsync(configureRoutes: builder => builder.WithRBAC().WithRoutes<ProtectedRoutes>());
        using var login = await host.LoginAsync();
        login.EnsureSuccessStatusCode();
        using var denied = await host.SendAsync("/preview");
        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);

        await using var scope = host.Services.CreateAsyncScope();
        var access = scope.ServiceProvider.GetRequiredService<IRBAC>();
        await access.ForRole("reviewer").GivePermissionAsync(permission);
        await access.For(new User { Id = 1 }).AssignRoleAsync("reviewer");
        using var allowed = await host.SendAsync("/preview");
        Assert.Equal(HttpStatusCode.OK, allowed.StatusCode);
    }

    [Fact]
    public async Task PermissionRequirements_InvalidNames_ThrowDuringRegistration()
    {
        await using var app = await Application.Configure([]).BuildAsync();
        var endpoint = app.Routes.Get("/reports", () => "reports");

        Assert.Throws<ArgumentException>(() => endpoint.RequirePermission(default));
        Assert.Throws<ArgumentNullException>(() => endpoint.RequireAllPermissions(null!));
        Assert.Throws<ArgumentException>(() => endpoint.RequireAllPermissions());
        Assert.Throws<ArgumentException>(() => endpoint.RequireAllPermissions("reports.read", default));
        Assert.Throws<ArgumentNullException>(() => endpoint.RequireAnyPermission(null!));
        Assert.Throws<ArgumentException>(() => endpoint.RequireAnyPermission());
        Assert.Throws<ArgumentException>(() => endpoint.RequireAnyPermission("reports.read", default));
    }

    public sealed class ProtectedRoutes : IRouteDefinition
    {
        public void Map(Router routes)
        {
            routes.Get("/reports", () => "reports").RequireApiAuth().RequireCan("reports.view");
            routes.Get("/editor", () => "editor").RequireApiAuth().RequirePermission("reports.edit");
            routes.Get("/editor-and-reader", () => "both").RequireApiAuth().RequireAllPermissions("reports.read", "reports.edit");
            routes.Get("/preview", () => "preview").RequireApiAuth().RequireAnyPermission("reports.edit", "reports.read");
        }
    }
}
