using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using LaraSharp.Auth.RBAC;
using Microsoft.EntityFrameworkCore;

namespace LaraSharp.Auth;

[Table("personal_access_tokens")]
[Index(nameof(UserId))]
[Index(nameof(ServiceAccountId))]
[Index(nameof(CreatedBy))]
[Index(nameof(TokenHash), IsUnique = true)]
[Index(nameof(ExpiresAt))]
[Index(nameof(CreatedAt))]
public sealed class PersonalAccessToken
{
    private const int MaxAbilitiesJsonBytes = 65_535;
    private const int AbilityIndexThreshold = 16;
    internal const int MaxNameLength = 255;
    internal const int HashLength = 64;
    internal const string AllAbilities = "*";
    private readonly string? _validatedJson;
    private HashSet<string>? _abilityIndex;

    internal PersonalAccessToken()
    {
    }

    internal PersonalAccessToken((IReadOnlyList<string> Grants, string Json) abilities)
    {
        Abilities = abilities.Grants;
        _validatedJson = abilities.Json;
    }

    [Key]
    [Column("id")]
    public long Id { get; private set; }

    [Column("user_id")]
    public long? UserId { get; internal init; }

    [Column("service_account_id")]
    public long? ServiceAccountId { get; internal init; }

    internal PrincipalId? OwnerId
        => (UserId, ServiceAccountId) switch
        {
            (long user, null) => new PrincipalId(user),
            (null, long account) => new PrincipalId(account, IsServiceAccount: true),
            _ => null
        };

    [Column("created_by")]
    public long? CreatedBy { get; internal init; }

    [Column("name")]
    [MaxLength(MaxNameLength)]
    public string Name { get; internal init; } = string.Empty;

    [Column("token")]
    [MaxLength(HashLength)]
    [JsonIgnore]
    public string TokenHash { get; internal init; } = string.Empty;

    [Column("abilities", TypeName = "text")]
    [JsonIgnore]
    public string AbilitiesJson
    {
        get => _validatedJson ?? JsonSerializer.Serialize(Abilities);
        internal init
        {
            Abilities = Array.AsReadOnly(JsonSerializer.Deserialize<string[]>(value) ?? []);
            _validatedJson = null;
            _abilityIndex = null;
        }
    }

    [NotMapped]
    public IReadOnlyList<string> Abilities { get; internal init; } = [];

    [Column("last_used_at")]
    public DateTime? LastUsedAt
    {
        get => field is DateTime date ? DateTime.SpecifyKind(date, DateTimeKind.Utc) : null;
        internal set;
    }

    [Column("expires_at")]
    public DateTime? ExpiresAt
    {
        get => field is DateTime date ? DateTime.SpecifyKind(date, DateTimeKind.Utc) : null;
        internal init;
    }

    [Column("created_at")]
    public DateTime CreatedAt
    {
        get => DateTime.SpecifyKind(field, DateTimeKind.Utc);
        internal init;
    }

    [Column("updated_at")]
    public DateTime UpdatedAt
    {
        get => DateTime.SpecifyKind(field, DateTimeKind.Utc);
        internal set;
    }

    public bool Can(string ability)
    {
        if (Abilities.Count >= AbilityIndexThreshold)
        {
            var index = Volatile.Read(ref _abilityIndex);
            if (index is null)
            {
                index = Abilities.ToHashSet(StringComparer.Ordinal);
                Interlocked.CompareExchange(ref _abilityIndex, index, null);
            }

            return index.Contains(AllAbilities) || index.Contains(ability);
        }

        for (var i = 0; i < Abilities.Count; i++)
        {
            var grant = Abilities[i];
            if (grant == AllAbilities || grant == ability)
            {
                return true;
            }
        }

        return false;
    }

    public bool Can(PermissionName ability)
        => Can(ability.Value);

    internal static (IReadOnlyList<string> Grants, string Json) ValidateAbilities(IEnumerable<string>? abilities)
    {
        var grants = abilities?.ToArray() ?? [AllAbilities];

        if (grants.Any(string.IsNullOrWhiteSpace))
        {
            throw new ArgumentException("Abilities must have nonblank names.", nameof(abilities));
        }

        var json = JsonSerializer.Serialize(grants);
        var byteCount = Encoding.UTF8.GetByteCount(json);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(byteCount, MaxAbilitiesJsonBytes, nameof(abilities));

        return (Array.AsReadOnly(grants), json);
    }
}
