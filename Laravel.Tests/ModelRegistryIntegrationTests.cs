using Laravel.Database.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Laravel.Tests;

public class ModelRegistryIntegrationTests
{
    [Fact]
    public async Task WithDatabase_SelectedRegistries_AreIsolatedAndRunBeforeContextOverrides()
    {
        ModelOptions? captured = null;
        var first = Application.Configure([]).WithDatabase<RegistryContext>(
            options => options.UseSqlite("Data Source=:memory:"),
            models: options =>
            {
                captured = options;
                options.AddRegistry<FirstRegistry>();
                options.AddRegistry<FirstRegistry>();
            });
        var empty = Application.Configure([]).WithDatabase<RegistryContext>(options => options.UseSqlite("Data Source=:memory:"));
        var second = Application.Configure([]).WithDatabase<RegistryContext>(
            options => options.UseSqlite("Data Source=:memory:"),
            models: options => options.AddRegistry<SecondRegistry>());

        Assert.Throws<InvalidOperationException>(() => captured!.AddRegistry<SecondRegistry>());

        await using var firstApp = await first.BuildAsync();
        await using var emptyApp = await empty.BuildAsync();
        await using var secondApp = await second.BuildAsync();
        await using var firstScope = firstApp.NativeApp.Services.CreateAsyncScope();
        await using var emptyScope = emptyApp.NativeApp.Services.CreateAsyncScope();
        await using var secondScope = secondApp.NativeApp.Services.CreateAsyncScope();
        var firstContext = firstScope.ServiceProvider.GetRequiredService<RegistryContext>();
        var emptyContext = emptyScope.ServiceProvider.GetRequiredService<RegistryContext>();
        var secondContext = secondScope.ServiceProvider.GetRequiredService<RegistryContext>();

        Assert.NotNull(firstContext.Model.FindEntityType(typeof(FirstModel)));
        Assert.Null(firstContext.Model.FindEntityType(typeof(SecondModel)));
        Assert.Equal("renamed", firstContext.Model.FindEntityType(typeof(FirstModel))!.FindProperty(nameof(FirstModel.Name))!.GetColumnName());
        Assert.Null(emptyContext.Model.FindEntityType(typeof(FirstModel)));
        Assert.Null(emptyContext.Model.FindEntityType(typeof(SecondModel)));
        Assert.NotNull(secondContext.Model.FindEntityType(typeof(SecondModel)));
        Assert.Null(secondContext.Model.FindEntityType(typeof(FirstModel)));

        var keys = firstContext.GetService<IModelCacheKeyFactory>();
        Assert.NotEqual(keys.Create(firstContext, false), keys.Create(emptyContext, false));
        Assert.NotEqual(keys.Create(firstContext, false), keys.Create(secondContext, false));
        Assert.NotEqual(keys.Create(secondContext, false), keys.Create(emptyContext, false));
        Assert.NotEqual(keys.Create(firstContext, false), keys.Create(firstContext, true));

        var firstDesignModel = firstContext.GetService<IDesignTimeModel>().Model;
        var emptyDesignModel = emptyContext.GetService<IDesignTimeModel>().Model;
        var secondDesignModel = secondContext.GetService<IDesignTimeModel>().Model;
        Assert.NotNull(firstDesignModel.FindEntityType(typeof(FirstModel)));
        Assert.Null(firstDesignModel.FindEntityType(typeof(SecondModel)));
        Assert.Null(emptyDesignModel.FindEntityType(typeof(FirstModel)));
        Assert.Null(emptyDesignModel.FindEntityType(typeof(SecondModel)));
        Assert.NotNull(secondDesignModel.FindEntityType(typeof(SecondModel)));
        Assert.Null(secondDesignModel.FindEntityType(typeof(FirstModel)));
        Assert.Equal("renamed", firstDesignModel.FindEntityType(typeof(FirstModel))!.FindProperty(nameof(FirstModel.Name))!.GetColumnName());
    }

    [Fact]
    public async Task WithDatabase_MultipleRegistries_IncludeAllSelectedModels()
    {
        var builder = Application.Configure([]).WithDatabase<RegistryContext>(
            options => options.UseSqlite("Data Source=:memory:"),
            models: options =>
            {
                options.AddRegistry<FirstRegistry>();
                options.AddRegistry<SecondRegistry>();
            });
        await using var app = await builder.BuildAsync();
        await using var scope = app.NativeApp.Services.CreateAsyncScope();
        var model = scope.ServiceProvider.GetRequiredService<RegistryContext>().Model;

        Assert.NotNull(model.FindEntityType(typeof(FirstModel)));
        Assert.NotNull(model.FindEntityType(typeof(SecondModel)));
    }

    public sealed class RegistryContext(DbContextOptions<RegistryContext> options) : DbContext(options)
    {
        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            if (modelBuilder.Model.FindEntityType(typeof(FirstModel)) is not null)
            {
                modelBuilder.Entity<FirstModel>().Property(model => model.Name).HasColumnName("renamed");
            }
        }
    }

    public sealed class FirstModel : Model
    {
        public int Id { get; set; }
        public string Name { get; set; } = "";
    }

    public sealed class SecondModel : Model
    {
        public int Id { get; set; }
    }

    public sealed class FirstRegistry : IGeneratedModelRegistry
    {
        public static IReadOnlyList<Type> Models => [typeof(FirstModel)];
    }

    public sealed class SecondRegistry : IGeneratedModelRegistry
    {
        public static IReadOnlyList<Type> Models => [typeof(SecondModel)];
    }
}
