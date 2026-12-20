using Laravel.ExampleApp.Generated;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Laravel.ExampleApp.Database;

public sealed class ExampleDbContextFactory : IDesignTimeDbContextFactory<ExampleDbContext>
{
    public ExampleDbContext CreateDbContext(string[] args)
        => CreateOptionsAsync(args).GetAwaiter().GetResult();

    private static async Task<ExampleDbContext> CreateOptionsAsync(string[] args)
    {
        var app = await Laravel.Application.Configure(args)
            .WithDatabase<ExampleDbContext>(
                models: models =>
                {
                    models.AddRegistry<Models>();
                    models.AddRegistry<ExamplePackage.Generated.Models>();
                },
                defaultConnectionString: "Data Source=example.db")
            .BuildAsync();

        try
        {
            var scope = app.NativeApp.Services.CreateAsyncScope();

            try
            {
                var options = scope.ServiceProvider.GetRequiredService<DbContextOptions<ExampleDbContext>>();

                return new ExampleDbContext(options) { DesignTimeHost = app, DesignTimeScope = scope };
            }
            catch
            {
                await scope.DisposeAsync();

                throw;
            }
        }
        catch
        {
            await app.DisposeAsync();

            throw;
        }
    }
}
