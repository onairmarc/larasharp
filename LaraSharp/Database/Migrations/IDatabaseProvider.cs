using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Migrations.Operations;

namespace LaraSharp.Database.Migrations;

public interface IDatabaseProvider
{
    string EfProviderName { get; }
    Task<bool> HistoryExistsAsync(DbContext context, CancellationToken cancellationToken);
    Task EnsureHistoryTableAsync(DbContext context, IReadOnlyList<MigrationOperation> operations, CancellationToken cancellationToken);
    Task PreflightAsync(DbContext context, IReadOnlyList<(string Name, Migration Migration)> migrations, bool up, CancellationToken cancellationToken);
    Task ExecuteAsync(DbContext context, IReadOnlyList<MigrationOperation> operations, CancellationToken cancellationToken);
}
