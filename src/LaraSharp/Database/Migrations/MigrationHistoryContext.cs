using Microsoft.EntityFrameworkCore;

namespace LaraSharp.Database.Migrations;

internal sealed class MigrationHistoryContext(DbContextOptions<MigrationHistoryContext> options) : DbContext(options)
{
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<HistoryEntry>(entity =>
        {
            entity.ToTable("migrations");
            entity.HasKey(row => row.Id);
            entity.Property(row => row.Id).HasColumnName("id").ValueGeneratedOnAdd();
            entity.Property(row => row.Name).HasColumnName("migration").IsRequired();
            entity.Property(row => row.Batch).HasColumnName("batch");
        });
    }
}

internal sealed class HistoryEntry
{
    public long Id { get; set; }
    public required string Name { get; set; }
    public int Batch { get; set; }
}

internal sealed class HistorySnapshot
{
    public HashSet<string> Names { get; } = new(StringComparer.Ordinal);
    public int? MaximumBatch { get; private set; }
    public List<HistoryEntry> Latest { get; } = [];

    public static async Task<HistorySnapshot> ReadAsync(MigrationHistoryContext historyContext, CancellationToken cancellationToken)
    {
        const int pageSize = 256;
        var history = new HistorySnapshot();
        long? lastId = null;

        while (true)
        {
            var query = historyContext.Set<HistoryEntry>().AsNoTracking();

            if (lastId.HasValue)
            {
                query = query.Where(row => row.Id > lastId.Value);
            }

            var page = await query.OrderBy(row => row.Id).Take(pageSize).ToListAsync(cancellationToken);

            foreach (var row in page)
            {
                history.Names.Add(row.Name);

                if (history.MaximumBatch is null || row.Batch > history.MaximumBatch)
                {
                    history.MaximumBatch = row.Batch;
                    history.Latest.Clear();
                }

                if (row.Batch == history.MaximumBatch)
                {
                    history.Latest.Add(row);
                }
            }

            if (page.Count < pageSize)
            {
                return history;
            }

            lastId = page[^1].Id;
        }
    }
}