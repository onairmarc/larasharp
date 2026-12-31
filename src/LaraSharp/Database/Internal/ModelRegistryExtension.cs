using LaraSharp.Auth;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Metadata.Conventions;
using Microsoft.EntityFrameworkCore.Metadata.Conventions.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace LaraSharp.Database.Internal;

internal sealed class ModelRegistryExtension(
    IReadOnlyList<Type> registries, IReadOnlyList<Type> models, Type factoryType, Type? additionalModel, bool apiTokens) : IDbContextOptionsExtension
{
    public IReadOnlyList<Type> Registries { get; } = registries;
    public Type? AdditionalModel { get; } = additionalModel;
    public bool ApiTokens { get; } = apiTokens;

    public IEnumerable<Type> Models
    {
        get
        {
            var selected = AdditionalModel is null || models.Contains(AdditionalModel) ? models : models.Append(AdditionalModel);

            return ApiTokens ? selected.Prepend(typeof(PersonalAccessToken)) : selected;
        }
    }

    private Type FactoryType { get; } = factoryType;

    public DbContextOptionsExtensionInfo Info
        => new ExtensionInfo(this);

    internal static void Configure(
        DbContextOptionsBuilder builder, IReadOnlyList<Type> registries, IReadOnlyList<Type> models, Type? additionalModel, bool apiTokens = false)
    {
        var replacements = GetCoreOptions(builder.Options)?.ReplacedServices;
        var specific = replacements?.GetValueOrDefault((typeof(IModelCacheKeyFactory), typeof(ModelCacheKeyFactory)));
        var factory = specific ?? replacements?.GetValueOrDefault((typeof(IModelCacheKeyFactory), null)) ?? typeof(ModelCacheKeyFactory);

        if (specific is not null)
        {
            builder.ReplaceService<IModelCacheKeyFactory, ModelCacheKeyFactory, ModelRegistryCacheKeyFactory>();
        }

        builder.ReplaceService<IModelCacheKeyFactory, ModelRegistryCacheKeyFactory>();
        ((IDbContextOptionsBuilderInfrastructure)builder).AddOrUpdateExtension(new ModelRegistryExtension(registries, models, factory, additionalModel, apiTokens));
    }

    public void ApplyServices(IServiceCollection services)
    {
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IConventionSetPlugin, ModelRegistryConvention>());
        services.AddSingleton(provider => new RegistryInnerCacheKeyFactory((IModelCacheKeyFactory)ActivatorUtilities.CreateInstance(provider, FactoryType)));
    }

    private static CoreOptionsExtension? GetCoreOptions(IDbContextOptions options)
    {
        var core = options.FindExtension<CoreOptionsExtension>();

        if (core?.InternalServiceProvider is not null)
        {
            throw new InvalidOperationException("WithDatabase does not support UseInternalServiceProvider; let EF Core manage its internal services.");
        }

        return core;
    }

    public void Validate(IDbContextOptions options)
    {
        var replacements = GetCoreOptions(options)?.ReplacedServices;
        var specific = replacements?.GetValueOrDefault((typeof(IModelCacheKeyFactory), typeof(ModelCacheKeyFactory)));

        if (replacements?.GetValueOrDefault((typeof(IModelCacheKeyFactory), null)) != typeof(ModelRegistryCacheKeyFactory)
            || specific is not null && specific != typeof(ModelRegistryCacheKeyFactory))
        {
            throw new InvalidOperationException("Configure the model cache key factory in WithDatabase, not in OnConfiguring.");
        }
    }

    private sealed class ExtensionInfo(IDbContextOptionsExtension extension) : DbContextOptionsExtensionInfo(extension)
    {
        public override bool IsDatabaseProvider
            => false;

        public override string LogFragment
            => "";

        public override int GetServiceProviderHashCode()
            => ((ModelRegistryExtension)Extension).FactoryType.GetHashCode();
        public override bool ShouldUseSameServiceProvider(DbContextOptionsExtensionInfo other)
            => other is ExtensionInfo info && ((ModelRegistryExtension)Extension).FactoryType == ((ModelRegistryExtension)info.Extension).FactoryType;
        public override void PopulateDebugInfo(IDictionary<string, string> debugInfo)
        {
        }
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

    public void ProcessModelFinalizing(IConventionModelBuilder modelBuilder, IConventionContext<IConventionModelBuilder> context)
    {
        var extension = options.FindExtension<ModelRegistryExtension>();
        if (modelBuilder.Metadata.FindEntityType(typeof(HistoryRow)) is null)
        {
            // EF discovers the key properties after model initialization.
            if (extension is { ApiTokens: true, AdditionalModel: { } userType })
            {
                var user = modelBuilder.Metadata.FindEntityType(userType)!;
                var token = modelBuilder.Metadata.FindEntityType(typeof(PersonalAccessToken))!;
                token.Builder.HasRelationship(user, [token.FindProperty(nameof(PersonalAccessToken.UserId))!], fromDataAnnotation: true)
                    ?.OnDelete(DeleteBehavior.Cascade, fromDataAnnotation: true);
            }

            return;
        }

        foreach (var model in extension?.Models ?? [])
        {
            var entity = modelBuilder.Metadata.FindEntityType(model);

            if (entity is not null)
            {
                modelBuilder.HasNoEntityType(entity, true);
            }
        }
    }

    public void ProcessModelInitialized(IConventionModelBuilder modelBuilder, IConventionContext<IConventionModelBuilder> context)
    {
        foreach (var model in options.FindExtension<ModelRegistryExtension>()?.Models ?? [])
        {
            modelBuilder.Entity(model, fromDataAnnotation: true);
        }
    }
}

internal sealed record RegistryInnerCacheKeyFactory(IModelCacheKeyFactory Factory);

internal sealed class ModelRegistryCacheKeyFactory(RegistryInnerCacheKeyFactory inner) : IModelCacheKeyFactory
{
    public object Create(DbContext context, bool designTime)
    {
        var extension = context.GetService<IDbContextOptions>().FindExtension<ModelRegistryExtension>();
        var identity = string.Join("|", (extension?.Registries ?? []).Select(type => type.AssemblyQualifiedName));

        return (inner.Factory.Create(context, designTime), identity, extension?.AdditionalModel, extension?.ApiTokens);
    }

    public object Create(DbContext context)
        => Create(context, false);
}
