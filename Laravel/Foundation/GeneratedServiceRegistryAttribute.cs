using Microsoft.Extensions.DependencyInjection;

namespace Laravel.Foundation;

[AttributeUsage(AttributeTargets.Assembly)]
public abstract class GeneratedServiceRegistryAttribute : Attribute
{
    public abstract void Register(IServiceCollection services);
}
