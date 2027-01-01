using LaraSharp.Auth.Access;
using LaraSharp.Auth.RBAC;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace LaraSharp.Auth;

public static class AuthorizationExtensions
{
    /// <summary>Checks a model bound by ASP.NET Core before the minimal API handler runs.</summary>
    public static RouteHandlerBuilder RequireCan<TModel>(this RouteHandlerBuilder builder, AbilityName ability, string parameter) where TModel : class
    {
        ArgumentNullException.ThrowIfNull(ability);
        ArgumentException.ThrowIfNullOrWhiteSpace(parameter);

        return builder.RequireAuthorization(new EndpointAuthorization(EndpointAuthorization.SignedIn)).AddEndpointFilterFactory((factory, next) =>
        {
            var index = Array.FindIndex(factory.MethodInfo.GetParameters(), argument =>
                argument.Name == parameter && argument.ParameterType == typeof(TModel));
            if (index < 0)
            {
                throw new InvalidOperationException($"RequireCan needs a handler parameter named '{parameter}' of type {typeof(TModel)}.");
            }

            return async invocation =>
            {
                if (invocation.Arguments[index] is not TModel resource)
                {
                    return Results.NotFound();
                }

                var gate = invocation.HttpContext.RequestServices.GetRequiredService<IGate>();
                await gate.AuthorizeAsync(ability, resource);
                return await next(invocation);
            };
        });
    }

    public static TBuilder RequireCan<TBuilder>(this TBuilder builder, AbilityName ability) where TBuilder : IEndpointConventionBuilder
    {
        ArgumentNullException.ThrowIfNull(ability);

        return builder.RequireAuthorization(EndpointAuthorization.ForUser<IGate>(async gate =>
        {
            var response = await gate.InspectAsync(ability);
            if (response.StatusCode == StatusCodes.Status404NotFound)
            {
                response.Authorize();
            }

            return response.Allowed;
        }));
    }

    public static TBuilder RequireRole<TBuilder>(this TBuilder builder, RoleName role) where TBuilder : IEndpointConventionBuilder
        => builder.RequireAllRoles(role);

    public static TBuilder RequireAnyRole<TBuilder>(this TBuilder builder, params RoleName[] roles) where TBuilder : IEndpointConventionBuilder
        => RequireAccess(builder, roles, (access, names) => access.HasAnyRoleAsync(names));

    public static TBuilder RequireAllRoles<TBuilder>(this TBuilder builder, params RoleName[] roles) where TBuilder : IEndpointConventionBuilder
        => RequireAccess(builder, roles, (access, names) => access.HasAllRolesAsync(names));

    public static TBuilder RequirePermission<TBuilder>(this TBuilder builder, PermissionName permission) where TBuilder : IEndpointConventionBuilder
        => builder.RequireAllPermissions(permission);

    public static TBuilder RequireAnyPermission<TBuilder>(this TBuilder builder, params PermissionName[] permissions) where TBuilder : IEndpointConventionBuilder
        => RequireAccess(builder, permissions, (access, names) => access.HasAnyPermissionAsync(names));

    public static TBuilder RequireAllPermissions<TBuilder>(this TBuilder builder, params PermissionName[] permissions) where TBuilder : IEndpointConventionBuilder
        => RequireAccess(builder, permissions, (access, names) => access.HasAllPermissionsAsync(names));

    private static TBuilder RequireAccess<TBuilder, TName>(TBuilder builder, TName[] names, Func<IAccess, TName[], Task<bool>> check)
        where TBuilder : IEndpointConventionBuilder
        where TName : struct
    {
        ArgumentNullException.ThrowIfNull(names);
        if (names.Length == 0 || names.Contains(default))
        {
            throw new ArgumentException("Specify at least one nonblank name.", nameof(names));
        }

        var required = names.ToArray();
        return builder.RequireAuthorization(EndpointAuthorization.ForUser<IAccess>(access => check(access, required)));
    }
}
