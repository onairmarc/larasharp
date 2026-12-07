using Laravel.Routing;
using Microsoft.AspNetCore.Builder;

namespace Laravel;

public static class Application
{
    public static ApplicationBuilder Configure(string[] args) => new(WebApplication.CreateBuilder(args));
}

public sealed class ApplicationBuilder(WebApplicationBuilder builder)
{
    public WebApplicationBuilder NativeBuilder { get; } = builder;

    public ApplicationBuilder WithRoutes<T>() where T : class, IRouteDefinition
    {
        NativeBuilder.Services.AddRouteDefinition<T>();
        return this;
    }

    public WebApplication Build()
    {
        var app = NativeBuilder.Build();

        try
        {
            app.MapRouteDefinitions();
        }
        catch (Exception mappingError)
        {
            try
            {
                ((IDisposable)app).Dispose();
            }
            catch (Exception disposalError)
            {
                throw new AggregateException(mappingError, disposalError);
            }

            throw;
        }

        return app;
    }
}
