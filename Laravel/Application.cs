using Laravel.Routing;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Mvc.ApplicationModels;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.Extensions.DependencyInjection;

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
        var router = new Router();
        NativeBuilder.Services.AddSingleton(router);
        NativeBuilder.Services.AddControllers();
        NativeBuilder.Services.AddSingleton<IApplicationModelProvider, RouteAppModelProvider>();
        var app = NativeBuilder.Build();

        try
        {
            if (NativeBuilder.Services.Any(descriptor => descriptor.ServiceType == typeof(IActionDescriptorChangeProvider)))
            {
                throw new InvalidOperationException("MVC action descriptor change providers are not supported; restart the application to change routes.");
            }

            app.MapRouteDefinitions(router);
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