using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;

namespace LaraSharp.Auth.RBAC;

[Table("roles")]
public sealed class Role : RBACGrant;

[Table("permissions")]
public sealed class Permission : RBACGrant;

[Index(nameof(Name), IsUnique = true)]
public abstract class RBACGrant
{
    internal const int MaxNameLength = 255;

    internal RBACGrant()
    {
    }

    [Column("id")]
    public long Id { get; internal set; }

    [Column("name")]
    [MaxLength(MaxNameLength)]
    [MySqlCollation("utf8mb4_bin")]
    public required string Name { get; init; }

    [Column("display_name"), MaxLength(255)]
    public string? DisplayName { get; set; }

    [Column("description"), MaxLength(1024)]
    public string? Description { get; set; }

    [Column("created_at")]
    public DateTime? CreatedAt { get; init; } = DateTime.UtcNow;

    [Column("updated_at")]
    public DateTime? UpdatedAt { get; set; } = DateTime.UtcNow;
}