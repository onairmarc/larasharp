using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;

namespace LaraSharp.Auth.RBAC;

[Table("role_user")]
[PrimaryKey(nameof(UserId), nameof(TeamId), nameof(RoleId))]
internal sealed class UserRole
{
    [Column("user_id")]
    public long UserId { get; init; }

    [Column("team_id")]
    public long TeamId { get; init; }

    [Column("role_id")]
    public long RoleId { get; private set; }

    public required Role Role { get; init; }
}

[Table("role_service_account")]
[PrimaryKey(nameof(ServiceAccountId), nameof(TeamId), nameof(RoleId))]
internal sealed class ServiceAccountRole
{
    [Column("service_account_id")]
    public long ServiceAccountId { get; init; }

    [Column("team_id")]
    public long TeamId { get; init; }

    [Column("role_id")]
    public long RoleId { get; private set; }

    public required Role Role { get; init; }
}

[Table("permission_role")]
[PrimaryKey(nameof(RoleId), nameof(PermissionId))]
internal sealed class RolePermission
{
    [Column("role_id")]
    public long RoleId { get; private set; }

    [Column("permission_id")]
    public long PermissionId { get; private set; }

    public required Role Role { get; init; }

    public required Permission Permission { get; init; }
}
