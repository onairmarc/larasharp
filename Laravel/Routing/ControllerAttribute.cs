using Microsoft.Extensions.DependencyInjection;

namespace Laravel.Routing;

[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class ControllerAttribute : Attribute;

[AttributeUsage(AttributeTargets.Assembly)]
public abstract class GeneratedServiceRegistryAttribute : Attribute
{
    public abstract void Register(IServiceCollection services);
}