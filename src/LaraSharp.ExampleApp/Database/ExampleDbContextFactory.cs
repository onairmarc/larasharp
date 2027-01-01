using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace LaraSharp.ExampleApp.Database;

public sealed class ExampleDbContextFactory : IDesignTimeDbContextFactory<ExampleDbContext>
{
    public ExampleDbContext CreateDbContext(string[] args)
        => CreateOptionsAsync(args).GetAwaiter().GetResult();

    private static async Task<ExampleDbContext> CreateOptionsAsync(string[] args)
    {
        var app = await LaraSharp.Application.Configure(args)
            .WithDatabase<ExampleDbContext>(
                models: ExampleDbContext.ConfigureModels,
                defaultConnectionString: "Data Source=example.db")
            .WithAuthentication()
            .WithApiTokens()
            .WithRBAC()
            .BuildAsync();

        try
        {
            var scope = app.NativeApp.Services.CreateAsyncScope();

            try
            {
                var options = scope.ServiceProvider.GetRequiredService<DbContextOptions<ExampleDbContext>>();

                return new ExampleDbContext(options, scope, app);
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
