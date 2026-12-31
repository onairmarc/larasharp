using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace LaraSharp.Auth.RBAC.Database;

internal static class RBACModels
{
    internal const int MaxNameLength = 255;

    internal static IEnumerable<Type> Types =>
        [typeof(UserRole), typeof(UserPermission), typeof(RolePermission), typeof(Role), typeof(Permission)];

    internal static void Configure(IConventionModelBuilder builder, Type userType)
    {
        var user = builder.Metadata.FindEntityType(userType)!;
        ConfigureUser(typeof(UserRole), nameof(UserRole.UserId));
        ConfigureUser(typeof(UserPermission), nameof(UserPermission.UserId));

        void ConfigureUser(Type type, string property)
        {
            var assignment = builder.Metadata.FindEntityType(type)!;
            var userId = assignment.FindProperty(property)!;
            assignment.Builder.HasRelationship(user, [userId], fromDataAnnotation: true)
                ?.OnDelete(DeleteBehavior.Cascade, fromDataAnnotation: true);
        }
    }
}
