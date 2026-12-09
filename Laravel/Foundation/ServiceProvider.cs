using Microsoft.Extensions.DependencyInjection;

namespace Laravel.Foundation;

[AttributeUsage(AttributeTargets.Assembly)]
public abstract class GeneratedServiceRegistryAttribute : Attribute
{
    public abstract void Register(IServiceCollection services);
}

public abstract class ServiceProvider
{
    public virtual void Register(ApplicationBuilder builder) { }

    public virtual void Boot(Application app) { }
}
