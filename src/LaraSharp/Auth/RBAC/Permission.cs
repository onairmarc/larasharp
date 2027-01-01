using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;

namespace LaraSharp.Auth.RBAC;

[Table("permissions")]
[Index(nameof(Name), IsUnique = true)]
public sealed class Permission : Database.IRBACGrant
{
    [Column("id")]
    public long Id { get; private set; }

    [Column("name")]
    [MaxLength(Database.RBACModels.MaxNameLength)]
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
