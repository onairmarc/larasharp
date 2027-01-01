using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using LaraSharp.Auth.Database;
using LaraSharp.Database.Models;
using Microsoft.EntityFrameworkCore;

namespace LaraSharp.Auth;

[Table("service_accounts")]
public sealed class ServiceAccount : Model, IPrincipalIdentity
{
    internal const int MaxNameLength = 255;

    [Key]
    [Column("id")]
    public long Id { get; set; }

    [Column("name")]
    [MaxLength(MaxNameLength)]
    public required string Name { get; set; }

    [Column("is_enabled")]
    public bool IsEnabled { get; set; } = true;
}

public sealed class ServiceAccounts
{
    private readonly DbContext _database;

    internal ServiceAccounts(DbContext database)
        => _database = database;

    public async Task<ServiceAccount> CreateAsync(string name, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(name.Length, ServiceAccount.MaxNameLength);

        var account = new ServiceAccount { Name = name };
        await _database.InsertAuthRecordAsync(account, "creating a service account", cancellationToken);

        return account;
    }

    public Task<ServiceAccount?> FindAsync(long id, CancellationToken cancellationToken = default)
        => _database.Set<ServiceAccount>().AsNoTracking().SingleOrDefaultAsync(account => account.Id == id, cancellationToken);

    public Task<int> SetEnabledAsync(long id, bool enabled, CancellationToken cancellationToken = default)
        => _database.Set<ServiceAccount>().Where(account => account.Id == id)
            .ExecuteUpdateAsync(update => update.SetProperty(account => account.IsEnabled, enabled), cancellationToken);

    public Task<int> DeleteAsync(long id, CancellationToken cancellationToken = default)
        => _database.Set<ServiceAccount>().Where(account => account.Id == id).ExecuteDeleteAsync(cancellationToken);
}