using LaraSharp.Auth.RBAC;
using LaraSharp.Auth.RBAC.Database;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace LaraSharp.Auth.Database;

internal sealed record AuthModels(Type UserType, bool ApiTokens = false, bool RBAC = false)
{
    internal IEnumerable<Type> IncludeIn(IReadOnlyList<Type> models)
    {
        var selected = models.Contains(UserType) ? models : models.Append(UserType);

        if (RBAC)
        {
            selected = selected.Concat(RBACModels.Types);
        }

        return ApiTokens ? selected.Prepend(typeof(PersonalAccessToken)) : selected;
    }

    internal void ConfigureRelationships(IConventionModelBuilder builder)
    {
        // EF discovers the key properties after model initialization.
        var owner = builder.Metadata.FindEntityType(UserType)!;
        if (RBAC)
        {
            ConfigureUser(typeof(UserRole), nameof(UserRole.UserId));
            ConfigureUser(typeof(UserPermission), nameof(UserPermission.UserId));
        }

        if (ApiTokens)
        {
            ConfigureUser(typeof(PersonalAccessToken), nameof(PersonalAccessToken.UserId));
        }

        void ConfigureUser(Type type, string property)
        {
            var entity = builder.Metadata.FindEntityType(type)!;
            var userId = entity.FindProperty(property)!;
            entity.Builder.HasRelationship(owner, [userId], fromDataAnnotation: true)
                ?.OnDelete(DeleteBehavior.Cascade, fromDataAnnotation: true);
        }
    }
}
