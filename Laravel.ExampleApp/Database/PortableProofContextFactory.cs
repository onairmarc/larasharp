using System.Runtime.ExceptionServices;
using Laravel.ExampleApp.Generated;
using Laravel.ExamplePackage;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;
using ApplicationBuilder = Laravel.Foundation.ApplicationBuilder;

namespace Laravel.ExampleApp.Database;

public sealed class PortableProofContextFactory : IDesignTimeDbContextFactory<PortableProofContext>
{
    public PortableProofContext CreateDbContext(string[] args)
        => CreateContextAsync(args).GetAwaiter().GetResult();

    internal static ApplicationBuilder ConfigureProof(string[] args)
    {
        var builder = Laravel.Application.Configure(args)
            .WithDatabase<ExampleDbContext>(
                options => options.UseSqlite("Data Source=example.db"),
                models =>
                {
                    models.AddRegistry<Models>();
                    models.AddRegistry<ExamplePackage.Generated.Models>();
                });
        builder.NativeBuilder.Services.AddDbContext<PortableProofContext>((services, options) =>
        {
            var host = services.GetRequiredService<DbContextOptions<ExampleDbContext>>();
            var connection = RelationalOptionsExtension.Extract(host).ConnectionString;
            options.UseSqlite(connection, sqlite => sqlite.MigrationsHistoryTable("__EFMigrationsHistory_PortableProof"));
            options.ConfigureWarnings(warnings => warnings.Throw(RelationalEventId.PendingModelChangesWarning));
        });

        return builder;
    }

    private static async Task<PortableProofContext> CreateContextAsync(string[] args)
    {
        var app = await ConfigureProof(args).BuildAsync();
        AsyncServiceScope? scope = null;

        try
        {
            scope = app.NativeApp.Services.CreateAsyncScope();
            var options = scope.Value.ServiceProvider.GetRequiredService<DbContextOptions<PortableProofContext>>();
            var context = new PortableProofContext(options);
            context.AttachDesignTimeResources(scope.Value, app);

            return context;
        }
        catch (Exception error)
        {
            List<Exception> failures = [error];

            try
            {
                if (scope is not null)
                {
                    await scope.Value.DisposeAsync();
                }
            }
            catch (Exception cleanup)
            {
                failures.Add(cleanup);
            }

            try
            {
                await app.DisposeAsync();
            }
            catch (Exception cleanup)
            {
                failures.Add(cleanup);
            }

            if (failures.Count > 1)
            {
                throw new AggregateException(failures);
            }

            ExceptionDispatchInfo.Capture(error).Throw();

            throw;
        }
    }
}
