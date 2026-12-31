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
        if (RBAC)
        {
            RBACModels.Configure(builder, UserType);
        }

        if (!ApiTokens)
        {
            return;
        }

        // EF discovers the key properties after model initialization.
        var owner = builder.Metadata.FindEntityType(UserType)!;
        var token = builder.Metadata.FindEntityType(typeof(PersonalAccessToken))!;
        var userId = token.FindProperty(nameof(PersonalAccessToken.UserId))!;

        token.Builder.HasRelationship(owner, [userId], fromDataAnnotation: true)
            ?.OnDelete(DeleteBehavior.Cascade, fromDataAnnotation: true);
    }
}
