using System.Reflection;
using LaraSharp.Auth.Access;
using LaraSharp.Auth.RBAC;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace LaraSharp.Auth;

public static class AuthorizationExtensions
{
    /// <summary>Checks the handler's only parameter of type TModel after ASP.NET Core binds it.</summary>
    public static RouteHandlerBuilder RequireCan<TModel>(this RouteHandlerBuilder builder, AbilityName ability) where TModel : class
    {
        ArgumentNullException.ThrowIfNull(ability);

        return AuthorizeBoundModel<TModel>(builder, ability, null);
    }

    /// <summary>Selects a bound model by name when the handler takes more than one of the same type.</summary>
    public static RouteHandlerBuilder RequireCan<TModel>(this RouteHandlerBuilder builder, AbilityName ability, string parameter) where TModel : class
    {
        ArgumentNullException.ThrowIfNull(ability);
        ArgumentException.ThrowIfNullOrWhiteSpace(parameter);

        return AuthorizeBoundModel<TModel>(builder, ability, parameter);
    }

    private static RouteHandlerBuilder AuthorizeBoundModel<TModel>(RouteHandlerBuilder builder, AbilityName ability, string? parameter) where TModel : class
    {
        builder.RequireAuthorization(EndpointAuthorization.ForIdentity());

        return builder.AddEndpointFilterFactory((factory, next) =>
        {
            var index = ModelParameter<TModel>(factory.MethodInfo, parameter);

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

    private static int ModelParameter<TModel>(MethodInfo handler, string? name)
    {
        var matches = handler.GetParameters()
            .Where(parameter => parameter.ParameterType == typeof(TModel) && (name is null || parameter.Name == name))
            .ToArray();

        return matches switch
        {
            [var model] => model.Position,
            [] when name is not null => throw new InvalidOperationException($"RequireCan needs a handler parameter named '{name}' of type {typeof(TModel)}."),
            [] => throw new InvalidOperationException($"RequireCan needs a handler parameter of type {typeof(TModel)}."),
            _ => throw new InvalidOperationException($"Multiple parameters of type {typeof(TModel)}. Specify the parameter name in RequireCan.")
        };
    }

    public static TBuilder RequireCan<TBuilder>(this TBuilder builder, AbilityName ability) where TBuilder : IEndpointConventionBuilder
    {
        ArgumentNullException.ThrowIfNull(ability);

        return builder.RequireAuthorization(EndpointAuthorization.ForIdentity<IGate>(async gate =>
        {
            var response = await gate.InspectAsync(ability);

            if (response.StatusCode == StatusCodes.Status404NotFound)
            {
                response.Authorize();
            }

            return response.Allowed;
        }));
    }

    public static TBuilder RequirePermission<TBuilder>(this TBuilder builder, PermissionName permission) where TBuilder : IEndpointConventionBuilder
        => builder.RequireAllPermissions(permission);

    public static TBuilder RequireAnyPermission<TBuilder>(this TBuilder builder, params PermissionName[] permissions) where TBuilder : IEndpointConventionBuilder
        => RequireAccess(builder, permissions, (access, names) => access.HasAnyPermissionAsync(names));

    public static TBuilder RequireAllPermissions<TBuilder>(this TBuilder builder, params PermissionName[] permissions) where TBuilder : IEndpointConventionBuilder
        => RequireAccess(builder, permissions, (access, names) => access.HasAllPermissionsAsync(names));

    private static TBuilder RequireAccess<TBuilder>(TBuilder builder, PermissionName[] names, Func<IAccess, PermissionName[], Task<bool>> check)
        where TBuilder : IEndpointConventionBuilder
    {
        ArgumentNullException.ThrowIfNull(names);

        if (names.Length == 0 || names.Contains(default))
        {
            throw new ArgumentException("Specify at least one nonblank name.", nameof(names));
        }

        var required = names.ToArray();

        return builder.RequireAuthorization(EndpointAuthorization.ForIdentity<IAccess>(access => check(access, required)));
    }
}