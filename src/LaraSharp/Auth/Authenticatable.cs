using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Text.Json.Serialization;
using LaraSharp.Database.Models;
using Microsoft.EntityFrameworkCore;

namespace LaraSharp.Auth;

[Table("users")]
[Index(nameof(NormalizedEmail), IsUnique = true)]
public abstract class Authenticatable : Model, IPrincipalIdentity
{
    internal const int MaxEmailLength = 256;
    private const int StampLength = 36;

    [Key]
    [Column("id")]
    public long Id { get; set; }

    [Column("email")]
    [MaxLength(MaxEmailLength)]
    public string Email { get; set; } = string.Empty;

    [Column("normalized_email")]
    [MaxLength(MaxEmailLength)]
    [JsonIgnore]
    public string NormalizedEmail { get; set; } = string.Empty;

    [Column("password_hash")]
    [JsonIgnore]
    public string? PasswordHash { get; set; }

    [Column("security_stamp")]
    [MaxLength(StampLength)]
    [JsonIgnore]
    public string SecurityStamp { get; set; } = Guid.NewGuid().ToString();

    [Column("concurrency_stamp")]
    [MaxLength(StampLength)]
    [ConcurrencyCheck]
    [JsonIgnore]
    public string ConcurrencyStamp { get; set; } = Guid.NewGuid().ToString();

    [Column("email_verified_at")]
    public DateTime? EmailVerifiedAt
    {
        get => AsUtc(field);
        set => field = AsUtc(value);
    }

    [Column("lockout_end")]
    [JsonIgnore]
    public DateTime? LockoutEnd
    {
        get => AsUtc(field);
        set => field = AsUtc(value);
    }

    [Column("lockout_enabled")]
    [JsonIgnore]
    public bool LockoutEnabled { get; set; }

    [Column("access_failed_count")]
    [JsonIgnore]
    public int AccessFailedCount { get; set; }

    // Database providers can return stored UTC values without their DateTimeKind.
    private static DateTime? AsUtc(DateTime? value)
        => value switch
        {
            { Kind: DateTimeKind.Unspecified } date => DateTime.SpecifyKind(date, DateTimeKind.Utc),
            { Kind: DateTimeKind.Local } date => date.ToUniversalTime(),
            _ => value
        };
}
