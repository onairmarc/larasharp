using Laravel.Database.Models;
using Laravel.ExampleApp.Models;
using Laravel.ExamplePackage.Models;
using Microsoft.EntityFrameworkCore;

namespace Laravel.ExampleApp.Database;

public sealed class ExampleDbContext(DbContextOptions<ExampleDbContext> options) : DbContext(options)
{
    internal static void ConfigureModels(ModelOptions models)
    {
        models.AddRegistry<Generated.Models>();
        models.AddRegistry<ExamplePackage.Generated.Models>();
    }

    internal IAsyncDisposable? DesignTimeHost;
    internal IAsyncDisposable? DesignTimeScope;

    public override void Dispose()
    {
        try
        {
            base.Dispose();
        }
        finally
        {
            try
            {
                Interlocked.Exchange(ref DesignTimeScope, null)?.DisposeAsync().AsTask().GetAwaiter().GetResult();
            }
            finally
            {
                Interlocked.Exchange(ref DesignTimeHost, null)?.DisposeAsync().AsTask().GetAwaiter().GetResult();
            }
        }
    }

    public override async ValueTask DisposeAsync()
    {
        try
        {
            await base.DisposeAsync();
        }
        finally
        {
            try
            {
                var scope = Interlocked.Exchange(ref DesignTimeScope, null);

                if (scope is not null)
                {
                    await scope.DisposeAsync();
                }
            }
            finally
            {
                var host = Interlocked.Exchange(ref DesignTimeHost, null);

                if (host is not null)
                {
                    await host.DisposeAsync();
                }
            }
        }
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        if (modelBuilder.Model.FindEntityType(typeof(Widget)) is not null)
        {
            modelBuilder.Entity<Widget>(entity =>
            {
                entity.ToTable("widgets");
                entity.HasKey(widget => widget.Id).HasName("PK_widgets");
                entity.Property(widget => widget.Id).HasColumnName("id");
                entity.Property(widget => widget.Name).HasColumnName("name").HasMaxLength(255);
                entity.HasIndex(widget => widget.Name).IsUnique().HasDatabaseName("IX_widgets_name");
                entity.Property(widget => widget.Quantity).HasColumnName("quantity");
                entity.Property(widget => widget.PackageNoteId).HasColumnName("package_note_id");
                entity.Property(widget => widget.Description).HasColumnName("description");
                entity.HasOne<PackageNote>().WithMany().HasForeignKey(widget => widget.PackageNoteId)
                    .HasConstraintName("FK_widgets_package_notes_package_note_id");
                entity.Property(widget => widget.CreatedAt).HasColumnName("created_at");
                entity.Property(widget => widget.UpdatedAt).HasColumnName("updated_at");
            });
        }

        if (modelBuilder.Model.FindEntityType(typeof(PackageNote)) is not null)
        {
            modelBuilder.Entity<PackageNote>(entity =>
            {
                entity.ToTable("package_notes");
                entity.HasKey(note => note.Id).HasName("PK_package_notes");
                entity.Property(note => note.Id).HasColumnName("id");
                entity.Property(note => note.Text).HasColumnName("text").HasMaxLength(255);
            });
        }
    }
}
