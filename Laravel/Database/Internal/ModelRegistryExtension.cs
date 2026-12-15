using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Metadata.Conventions;
using Microsoft.EntityFrameworkCore.Metadata.Conventions.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Laravel.Database.Internal;

internal sealed class ModelRegistryExtension(IReadOnlyList<Type> registries, IReadOnlyList<Type> models) : IDbContextOptionsExtension
{
    public IReadOnlyList<Type> Registries { get; } = registries;
    public IReadOnlyList<Type> Models { get; } = models;
    public DbContextOptionsExtensionInfo Info => new ExtensionInfo(this);

    public void ApplyServices(IServiceCollection services) =>
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IConventionSetPlugin, ModelRegistryConvention>());

    public void Validate(IDbContextOptions options) { }

    private sealed class ExtensionInfo(IDbContextOptionsExtension extension) : DbContextOptionsExtensionInfo(extension)
    {
        public override bool IsDatabaseProvider => false;
        public override string LogFragment => "";
        public override int GetServiceProviderHashCode() => 0;
        public override bool ShouldUseSameServiceProvider(DbContextOptionsExtensionInfo other) => other is ExtensionInfo;
        public override void PopulateDebugInfo(IDictionary<string, string> debugInfo) { }
    }
}

internal sealed class ModelRegistryConvention(IDbContextOptions options) : IConventionSetPlugin, IModelInitializedConvention, IModelFinalizingConvention
{
    public ConventionSet ModifyConventions(ConventionSet conventionSet)
    {
        conventionSet.ModelInitializedConventions.Add(this);
        conventionSet.ModelFinalizingConventions.Add(this);
        return conventionSet;
    }

    public void ProcessModelInitialized(IConventionModelBuilder modelBuilder, IConventionContext<IConventionModelBuilder> context)
    {
        foreach (var model in options.FindExtension<ModelRegistryExtension>()?.Models ?? [])
            modelBuilder.Entity(model, fromDataAnnotation: true);
    }

    public void ProcessModelFinalizing(IConventionModelBuilder modelBuilder, IConventionContext<IConventionModelBuilder> context)
    {
        if (modelBuilder.Metadata.FindEntityType(typeof(HistoryRow)) is null)
            return;

        foreach (var model in options.FindExtension<ModelRegistryExtension>()?.Models ?? [])
        {
            var entity = modelBuilder.Metadata.FindEntityType(model);
            if (entity is not null)
                modelBuilder.HasNoEntityType(entity, true);
        }
    }
}

internal sealed class ModelRegistryCacheKeyFactory : IModelCacheKeyFactory
{
    public object Create(DbContext context, bool designTime)
    {
        var extension = context.GetService<IDbContextOptions>().FindExtension<ModelRegistryExtension>();
        var identity = string.Join("|", (extension?.Registries ?? []).Select(type => type.AssemblyQualifiedName));
        return (context.GetType(), designTime, identity);
    }

    public object Create(DbContext context) => Create(context, false);
}
