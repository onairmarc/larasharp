using System.Linq.Expressions;
using System.Reflection;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing.Patterns;

namespace Laravel.Routing;

public sealed class Router
{
    private readonly object _gate;
    private readonly List<Action<IApplicationBuilder>> _middleware = [];
    private readonly Router? _parent;
    private readonly string _prefix;
    private readonly List<RouteRegistration> _routes;
    private bool _frozen;
    private string _namePrefix = "";

    public Router() : this([], new object(), null, "")
    {
    }

    private Router(List<RouteRegistration> routes, object gate, Router? parent, string prefix)
    {
        _routes = routes;
        _gate = gate;
        _parent = parent;
        _prefix = prefix;
    }

    private string FullPrefix => _parent is null ? "" : Join(_parent.FullPrefix, _prefix);
    private string FullNamePrefix => (_parent?.FullNamePrefix ?? "") + _namePrefix;

    internal IReadOnlyList<RouteRegistration> Routes
    {
        get
        {
            lock (_gate)
            {
                return _routes.ToArray();
            }
        }
    }

    public void Group(string prefix, Action<Router> configure)
    {
        ArgumentNullException.ThrowIfNull(prefix);
        ArgumentNullException.ThrowIfNull(configure);
        RejectTokens(prefix);
        lock (_gate)
        {
            EnsureMutable();
            configure(new Router(_routes, _gate, this, prefix));
        }
    }

    public void NamePrefix(string prefix)
    {
        ArgumentNullException.ThrowIfNull(prefix);
        RejectTokens(prefix);
        lock (_gate)
        {
            EnsureMutable();
            _namePrefix = prefix;
        }
    }

    public void Middleware<T>() where T : IMiddleware
    {
        lock (_gate)
        {
            EnsureMutable();
            _middleware.Add(builder => builder.UseMiddleware<T>());
        }
    }

    private static string Join(string prefix, string pattern)
    {
        var left = prefix.Trim('/');
        var right = pattern.TrimStart('/');
        return left.Length == 0 ? right : right.Length == 0 ? left + (pattern.EndsWith('/') ? "/" : "") : left + "/" + right;
    }

    public RouteRegistration Get(string pattern, Delegate handler)
    {
        ArgumentNullException.ThrowIfNull(handler);
        return Add(pattern, ["GET", "HEAD"], null, null, handler);
    }

    public RouteRegistration GetAction<TController, TResult>(string pattern, Expression<Func<TController, TResult>> action) => AddAction<TController>(pattern, ["GET", "HEAD"], action);

    public RouteRegistration GetAction<TController>(string pattern, Expression<Action<TController>> action) => AddAction<TController>(pattern, ["GET", "HEAD"], action);

    public RouteRegistration Post(string pattern, Delegate handler) => Match(["POST"], pattern, handler);
    public RouteRegistration Put(string pattern, Delegate handler) => Match(["PUT"], pattern, handler);
    public RouteRegistration Patch(string pattern, Delegate handler) => Match(["PATCH"], pattern, handler);
    public RouteRegistration Delete(string pattern, Delegate handler) => Match(["DELETE"], pattern, handler);
    public RouteRegistration Options(string pattern, Delegate handler) => Match(["OPTIONS"], pattern, handler);
    public RouteRegistration Query(string pattern, Delegate handler) => Match(["QUERY"], pattern, handler);

    public RouteRegistration PostAction<T, TResult>(string pattern, Expression<Func<T, TResult>> action) => MatchAction(["POST"], pattern, action);
    public RouteRegistration PutAction<T, TResult>(string pattern, Expression<Func<T, TResult>> action) => MatchAction(["PUT"], pattern, action);
    public RouteRegistration PatchAction<T, TResult>(string pattern, Expression<Func<T, TResult>> action) => MatchAction(["PATCH"], pattern, action);
    public RouteRegistration DeleteAction<T, TResult>(string pattern, Expression<Func<T, TResult>> action) => MatchAction(["DELETE"], pattern, action);
    public RouteRegistration OptionsAction<T, TResult>(string pattern, Expression<Func<T, TResult>> action) => MatchAction(["OPTIONS"], pattern, action);
    public RouteRegistration QueryAction<T, TResult>(string pattern, Expression<Func<T, TResult>> action) => MatchAction(["QUERY"], pattern, action);
    public RouteRegistration PostAction<T>(string pattern, Expression<Action<T>> action) => MatchAction(["POST"], pattern, action);
    public RouteRegistration PutAction<T>(string pattern, Expression<Action<T>> action) => MatchAction(["PUT"], pattern, action);
    public RouteRegistration PatchAction<T>(string pattern, Expression<Action<T>> action) => MatchAction(["PATCH"], pattern, action);
    public RouteRegistration DeleteAction<T>(string pattern, Expression<Action<T>> action) => MatchAction(["DELETE"], pattern, action);
    public RouteRegistration OptionsAction<T>(string pattern, Expression<Action<T>> action) => MatchAction(["OPTIONS"], pattern, action);
    public RouteRegistration QueryAction<T>(string pattern, Expression<Action<T>> action) => MatchAction(["QUERY"], pattern, action);

    public RouteRegistration Match(IEnumerable<string> methods, string pattern, Delegate handler)
    {
        ArgumentNullException.ThrowIfNull(handler);
        return Add(pattern, ValidateMethods(methods), null, null, handler);
    }

    public RouteRegistration MatchAction<T, TResult>(IEnumerable<string> methods, string pattern, Expression<Func<T, TResult>> action) => AddAction<T>(pattern, ValidateMethods(methods), action);

    public RouteRegistration MatchAction<T>(IEnumerable<string> methods, string pattern, Expression<Action<T>> action) => AddAction<T>(pattern, ValidateMethods(methods), action);

    public RouteRegistration Any(string pattern, Delegate handler)
    {
        ArgumentNullException.ThrowIfNull(handler);
        return Add(pattern, null, null, null, handler);
    }

    public RouteRegistration AnyAction<T, TResult>(string pattern, Expression<Func<T, TResult>> action) => AddAction<T>(pattern, null, action);
    public RouteRegistration AnyAction<T>(string pattern, Expression<Action<T>> action) => AddAction<T>(pattern, null, action);

    private static string[] ValidateMethods(IEnumerable<string> methods)
    {
        ArgumentNullException.ThrowIfNull(methods);
        var result = methods.ToArray();
        if (result.Length == 0 || result.Any(string.IsNullOrWhiteSpace))
        {
            throw new ArgumentException("At least one nonempty HTTP method is required.", nameof(methods));
        }
        return result;
    }

    private RouteRegistration AddAction<TController>(string pattern, string[]? methods, LambdaExpression expression)
    {
        ArgumentNullException.ThrowIfNull(expression);
        if (expression.Body is not MethodCallExpression call || call.Object != expression.Parameters[0] || !IsEligibleAction(call.Method))
        {
            throw new ArgumentException("The action must be a direct call to a public instance controller method.", nameof(expression));
        }

        return Add(pattern, methods, typeof(TController), call.Method, null);
    }

    private static bool IsEligibleAction(MethodInfo method) => method.IsPublic && !method.IsStatic && !method.IsGenericMethod;

    private RouteRegistration Add(string pattern, string[]? methods, Type? controller, MethodInfo? method, Delegate? handler)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pattern);
        RejectTokens(pattern);
        var normalized = Join(FullPrefix, pattern);
        var registration = new RouteRegistration(this, normalized, methods, (controller, method), handler);
        lock (_gate)
        {
            EnsureMutable();
            _routes.Add(registration);
        }
        return registration;
    }

    internal void EnsureMutable()
    {
        if (_parent is not null)
        {
            _parent.EnsureMutable();
        }
        else if (_frozen)
        {
            throw new InvalidOperationException("Routes are frozen after application build.");
        }
    }

    internal static void RejectTokens(string value)
    {
        if (value.Contains("[controller]", StringComparison.OrdinalIgnoreCase) ||
            value.Contains("[action]", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("MVC route replacement tokens are not supported.");
        }
    }

    internal void Freeze()
    {
        lock (_gate)
        {
            FreezeCore();
        }
    }

    private void FreezeCore()
    {
        EnsureMutable();
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var route in _routes)
        {
            route.ApplyNamePrefix();
            route.FreezeMiddleware();
            if (route.RouteName is not null && !names.Add(route.RouteName))
            {
                throw new InvalidOperationException($"Duplicate route name '{route.RouteName}'.");
            }
        }

        foreach (var group in _routes.Where(route => route.Method is not null).GroupBy(route => (route.Controller, route.Method)))
        {
            var parameters = group.First().Parsed.Parameters.Select(parameter => parameter.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
            if (group.Any(route => !parameters.SetEquals(route.Parsed.Parameters.Select(parameter => parameter.Name))))
            {
                throw new InvalidOperationException($"Routes for {group.Key.Method} must have identical parameter names.");
            }
        }

        _frozen = true;
    }

    internal void EnsureFrozen()
    {
        lock (_gate)
        {
            if (!_frozen)
            {
                throw new InvalidOperationException("MVC action discovery cannot run before route definitions have been collected.");
            }
        }
    }

    internal void SetName(RouteRegistration registration, string name)
    {
        lock (_gate)
        {
            EnsureMutable();
            registration.RouteName = name;
        }
    }

    internal void AddMiddleware<T>(RouteRegistration registration) where T : IMiddleware
    {
        lock (_gate)
        {
            EnsureMutable();
            registration.AddMiddleware(builder => builder.UseMiddleware<T>());
        }
    }

    internal IEnumerable<Action<IApplicationBuilder>> InheritedMiddleware() => (_parent?.InheritedMiddleware() ?? []).Concat(_middleware);

    internal string PrefixName(string name) => FullNamePrefix + name;
}

public sealed class RouteRegistration
{
    private readonly List<Action<IApplicationBuilder>> _middleware = [];
    private readonly Router _router;

    internal RouteRegistration(Router router, string pattern, string[]? methods, (Type? Controller, MethodInfo? Method) action, Delegate? handler)
    {
        _router = router;
        Pattern = pattern;
        Methods = methods;
        Parsed = RoutePatternFactory.Parse(pattern);
        Controller = action.Controller;
        Method = action.Method;
        Handler = handler;
    }

    internal string Pattern { get; }
    internal string[]? Methods { get; }
    internal RoutePattern Parsed { get; }
    internal Type? Controller { get; }
    internal MethodInfo? Method { get; }
    internal Delegate? Handler { get; }
    internal string? RouteName { get; set; }
    internal IReadOnlyList<Action<IApplicationBuilder>> MiddlewarePipeline { get; private set; } = [];

    internal void AddMiddleware(Action<IApplicationBuilder> middleware) => _middleware.Add(middleware);

    internal void FreezeMiddleware() => MiddlewarePipeline = _router.InheritedMiddleware().Concat(_middleware).ToArray();

    public RouteRegistration Middleware<T>() where T : IMiddleware
    {
        _router.AddMiddleware<T>(this);
        return this;
    }

    internal void ApplyNamePrefix()
    {
        if (RouteName is not null)
        {
            RouteName = _router.PrefixName(RouteName);
        }
    }

    public RouteRegistration Name(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        Router.RejectTokens(name);
        _router.SetName(this, name);
        return this;
    }
}