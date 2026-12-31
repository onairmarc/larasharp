using LaraSharp.Auth.Access;
using LaraSharp.Auth.RBAC;
using Microsoft.AspNetCore.Authorization;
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

        return builder.RequireAuthorization().AddEndpointFilterFactory((factory, next) =>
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

                var authorize = invocation.HttpContext.RequestServices.GetRequiredService<AuthorizeResource>();
                await authorize(ability, resource);
                return await next(invocation);
            };
        });
    }

    public static TBuilder RequireCan<TBuilder>(this TBuilder builder, AbilityName ability) where TBuilder : IEndpointConventionBuilder
    {
        ArgumentNullException.ThrowIfNull(ability);

        return builder.RequireAuthorization(new AccessRequirement.Gate(ability));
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
        return builder.RequireAuthorization(new AccessRequirement.Grants(access => check(access, required)));
    }
}

internal delegate Task AuthorizeResource(AbilityName ability, object resource);

internal abstract class AccessRequirement : AuthorizeAttribute, IAuthorizationRequirementData, IAuthorizationRequirement
{
    public IEnumerable<IAuthorizationRequirement> GetRequirements()
    {
        yield return this;
    }

    internal sealed class Gate(AbilityName ability) : AccessRequirement
    {
        internal AbilityName Ability { get; } = ability;
    }

    internal sealed class Grants(Func<IAccess, Task<bool>> check) : AccessRequirement
    {
        internal Func<IAccess, Task<bool>> Check { get; } = check;
    }
}
