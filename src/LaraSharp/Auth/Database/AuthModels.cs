using LaraSharp.Auth.RBAC;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace LaraSharp.Auth.Database;

internal sealed record AuthModels(Type UserType, bool ApiTokens = false, bool RBAC = false)
{
    internal IEnumerable<Type> IncludeIn(IReadOnlyList<Type> models)
    {
        var selected = models.Contains(UserType) ? models : models.Append(UserType);

        if (RBAC || ApiTokens)
        {
            selected = selected.Append(typeof(ServiceAccount));
        }

        if (RBAC)
        {
            selected = selected.Concat([typeof(UserRole), typeof(ServiceAccountRole), typeof(RolePermission), typeof(Role), typeof(Permission)]);
        }

        return ApiTokens ? selected.Prepend(typeof(PersonalAccessToken)) : selected;
    }

    internal void ConfigureRelationships(IConventionModelBuilder builder)
    {
        // EF discovers the key properties after model initialization.
        if (RBAC)
        {
            ConfigureOwner(typeof(UserRole), nameof(UserRole.UserId), UserType);
            ConfigureOwner(typeof(ServiceAccountRole), nameof(ServiceAccountRole.ServiceAccountId), typeof(ServiceAccount));
        }

        if (ApiTokens)
        {
            ConfigureOwner(typeof(PersonalAccessToken), nameof(PersonalAccessToken.UserId), UserType);
            ConfigureOwner(typeof(PersonalAccessToken), nameof(PersonalAccessToken.ServiceAccountId), typeof(ServiceAccount));
            ConfigureOwner(typeof(PersonalAccessToken), nameof(PersonalAccessToken.CreatedBy), UserType, DeleteBehavior.SetNull);
        }

        void ConfigureOwner(Type type, string property, Type ownerType, DeleteBehavior onDelete = DeleteBehavior.Cascade)
        {
            var owner = builder.Metadata.FindEntityType(ownerType)!;
            var entity = builder.Metadata.FindEntityType(type)!;
            var ownerId = entity.FindProperty(property)!;
            entity.Builder.HasRelationship(owner, [ownerId], fromDataAnnotation: true)
                ?.OnDelete(onDelete, fromDataAnnotation: true);
        }
    }
}
