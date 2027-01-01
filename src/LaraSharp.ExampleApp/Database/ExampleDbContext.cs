using LaraSharp.Auth;
using LaraSharp.Database.Models;
using LaraSharp.ExampleApp.Models;
using LaraSharp.ExamplePackage.Models;
using Microsoft.EntityFrameworkCore;

namespace LaraSharp.ExampleApp.Database;

public sealed class ExampleDbContext(DbContextOptions<ExampleDbContext> options) : DbContext(options)
{
    internal static Foundation.ApplicationBuilder ConfigureApplication(string[] args, Action<BrowserAuthOptions>? configureAuth = null)
        => Application.Configure(args)
            .WithDatabase<ExampleDbContext>(models: ConfigureModels, defaultConnectionString: "Data Source=example.db")
            .WithAuthentication(configureAuth)
            .WithApiTokens()
            .WithRBAC();

    internal static void ConfigureModels(ModelOptions models)
    {
        models.AddRegistry<Generated.Models>();
        models.AddRegistry<ExamplePackage.Generated.Models>();
    }

    private sealed record DesignTimeResources(IAsyncDisposable Scope, IAsyncDisposable Host);

    private DesignTimeResources? _designTime;

    internal ExampleDbContext(DbContextOptions<ExampleDbContext> options, IAsyncDisposable scope, IAsyncDisposable host)
        : this(options)
        => _designTime = new(scope, host);

    public override void Dispose()
    {
        try
        {
            base.Dispose();
        }
        finally
        {
            DisposeDesignTimeAsync().AsTask().GetAwaiter().GetResult();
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
            await DisposeDesignTimeAsync();
        }
    }

    private async ValueTask DisposeDesignTimeAsync()
    {
        if (Interlocked.Exchange(ref _designTime, null) is not { } resources)
        {
            return;
        }

        try
        {
            await resources.Scope.DisposeAsync().ConfigureAwait(false);
        }
        finally
        {
            await resources.Host.DisposeAsync().ConfigureAwait(false);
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
