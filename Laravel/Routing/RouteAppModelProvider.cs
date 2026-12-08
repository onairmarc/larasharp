using Microsoft.AspNetCore.Mvc.ActionConstraints;
using Microsoft.AspNetCore.Mvc.ApplicationModels;
using Microsoft.AspNetCore.Mvc.Routing;
using Microsoft.AspNetCore.Routing;

namespace Laravel.Routing;

internal sealed class RouteAppModelProvider(Router router) : IApplicationModelProvider
{
    public int Order => -999;

    public void OnProvidersExecuting(ApplicationModelProviderContext context)
    {
        router.EnsureFrozen();
        foreach (var controller in context.Result.Controllers.ToArray())
        {
            var routes = router.Routes.Where(route => route.Controller == controller.ControllerType.AsType()).ToArray();
            if (routes.Length == 0)
            {
                context.Result.Controllers.Remove(controller);
                continue;
            }

            RejectRouting(controller.Attributes, controller.Selectors);
            foreach (var action in controller.Actions.ToArray())
            {
                var matches = routes.Where(route => route.Method == action.ActionMethod).ToArray();
                if (matches.Length == 0)
                {
                    controller.Actions.Remove(action);
                    continue;
                }

                RejectRouting(action.Attributes, action.Selectors);
                var original = action.Selectors.Single();
                action.Selectors.Clear();
                foreach (var route in matches)
                {
                    var selector = new SelectorModel(original)
                    {
                        AttributeRouteModel = new AttributeRouteModel(new RouteAttributeAdapter(route))
                    };

                    if (route.Methods is not null)
                    {
                        selector.ActionConstraints.Add(new HttpMethodActionConstraint(route.Methods));
                        selector.EndpointMetadata.Add(new HttpMethodMetadata(route.Methods));
                    }

                    selector.EndpointMetadata.Add(route);
                    action.Selectors.Add(selector);
                }
            }
        }
    }

    public void OnProvidersExecuted(ApplicationModelProviderContext context)
    {
    }

    private static void RejectRouting(IEnumerable<object> attributes, IEnumerable<SelectorModel> selectors)
    {
        if (attributes.Any(attribute => attribute is IRouteTemplateProvider or IActionHttpMethodProvider or IHttpMethodMetadata) ||
            selectors.Any(selector => selector.AttributeRouteModel is not null ||
                                      selector.ActionConstraints.OfType<HttpMethodActionConstraint>().Any() ||
                                      selector.EndpointMetadata.OfType<IHttpMethodMetadata>().Any()))
        {
            throw new InvalidOperationException("Controller and action routing attributes and HTTP method constraints are not supported by Laravel routes.");
        }
    }

    private sealed class RouteAttributeAdapter(RouteRegistration route) : IRouteTemplateProvider
    {
        public string Template => "~/" + route.Pattern;
        public int? Order => null;
        public string? Name => route.RouteName;
    }
}
