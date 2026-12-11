using Laravel.Database;
using Laravel.Tests.TestSupport;
using FluentMigrator.Runner;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Xunit;

namespace Laravel.Tests;

public class MigrationBootOrderingTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CommandAndStartup_BootBeforeMigration(bool startup)
    {
        var probe = new MigrationBootProbe();
        var app = Application.RunAsync(startup ? [] : ["migrate"], builder =>
        {
            builder.NativeBuilder.Services.AddSingleton(probe);
            builder.NativeBuilder.Services.AddSingleton<MigrationBootCleanup>();
            builder.NativeBuilder.Services.AddSingleton(new CommandMigrationCallbacks(() =>
            {
                Assert.True(probe.Booted);
                probe.Executed = true;
            }, () => { }));
            builder.WithProvider<MigrationBootProvider>();
            builder.WithDatabase<DatabaseRegistrationTests.TestContext>(
                options => options.UseSqlite("Data Source=:memory:"),
                options =>
                {
                    options.UseProvider(new SqliteMigrationProvider(), "Data Source=:memory:");
                    options.AddMigration<CommandOwnedMigration>();
                },
                migrateOnStartup: startup);
            builder.NativeBuilder.WebHost.UseTestServer();
            builder.NativeBuilder.Services.AddHostedService<MigrationBootHostService>();
        });

        Assert.Equal(0, await app);
        Assert.True(probe.Booted);
        Assert.True(probe.Executed);
        Assert.Equal(startup, probe.Started);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CommandAndStartup_BootAndCleanupFail_DoNotResolveMigration(bool startup)
    {
        var probe = new MigrationBootProbe { FailBoot = true, FailCleanup = true };
        var app = new CommandDispatcher(new Laravel.Foundation.ApplicationOptions(startup ? [] : ["migrate"]), builder =>
        {
            builder.NativeBuilder.Services.AddSingleton(probe);
            builder.NativeBuilder.Services.AddSingleton<MigrationBootCleanup>();
            builder.NativeBuilder.Services.AddSingleton(new CommandMigrationCallbacks(() => probe.Executed = true, () => { }));
            builder.WithProvider<MigrationBootProvider>();
            builder.WithDatabase<DatabaseRegistrationTests.TestContext>(
                options => options.UseSqlite("Data Source=:memory:"),
                options =>
                {
                    options.UseProvider(new SqliteMigrationProvider(), "Data Source=:memory:");
                    options.AddMigration<CommandOwnedMigration>();
                },
                migrateOnStartup: startup);
            builder.NativeBuilder.Services.AddScoped<CommandOwnedMigration>(provider =>
            {
                probe.Resolved = true;
                return new CommandOwnedMigration(provider.GetRequiredService<CommandMigrationCallbacks>());
            });
            builder.NativeBuilder.Services.AddScoped<IMigrationRunner>(_ =>
            {
                probe.RunnerResolved = true;
                throw new InvalidOperationException("Runner must not be resolved.");
            });
            builder.NativeBuilder.WebHost.UseTestServer();
            builder.NativeBuilder.Services.AddHostedService<MigrationBootHostService>();
        });

        AggregateException error;
        if (startup)
            error = await Assert.ThrowsAsync<AggregateException>(() => app.RunAsync());
        else
        {
            Assert.NotEqual(0, await app.RunAsync());
            error = Assert.IsType<AggregateException>(app.Error);
        }

        Assert.Equal("boot failed", Assert.IsType<InvalidOperationException>(error.InnerExceptions[0].InnerException).Message);
        Assert.Equal("cleanup failed", Assert.IsType<InvalidOperationException>(error.InnerExceptions[1]).Message);
        Assert.False(probe.Resolved);
        Assert.False(probe.RunnerResolved);
        Assert.False(probe.Executed);
        Assert.False(probe.Started);
    }
}
