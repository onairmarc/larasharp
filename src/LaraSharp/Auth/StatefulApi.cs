using LaraSharp.Routing;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Cors.Infrastructure;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.Net.Http.Headers;

namespace LaraSharp.Auth;

public static class StatefulApi
{
    private const string FetchSiteHeader = "Sec-Fetch-Site";
    private const string XsrfHeader = "X-XSRF-TOKEN";
    private const string XsrfCookie = "XSRF-TOKEN";

    internal static bool IsFirstParty(HttpRequest request, ApiTokenOptions options)
    {
        var headers = request.Headers;
        var hasOrigin = headers.TryGetValue(HeaderNames.Origin, out var source);

        if (!hasOrigin && !headers.TryGetValue(HeaderNames.Referer, out source))
        {
            return !headers.TryGetValue(FetchSiteHeader, out var site) || site.ToString() is "same-origin" or "none";
        }

        if (source.Count != 1 || !Uri.TryCreate(source[0], UriKind.Absolute, out var uri) ||
            uri.Scheme is not ("https" or "http") || !uri.IsWellFormedOriginalString() || uri.UserInfo.Length != 0 ||
            uri.Fragment.Length != 0 || hasOrigin && uri.PathAndQuery != "/")
        {
            return false;
        }

        var host = request.Host;
        var sameOrigin = uri.Scheme.Equals(request.Scheme, StringComparison.OrdinalIgnoreCase) &&
                         uri.Host.Equals(host.Host, StringComparison.OrdinalIgnoreCase) &&
                         (host.Port is int port ? uri.Port == port : uri.IsDefaultPort);

        return sameOrigin || options.StatefulDomains.Contains(uri.Authority, StringComparer.OrdinalIgnoreCase) ||
               uri.IsDefaultPort && options.StatefulDomains.Contains($"{uri.Host}:{uri.Port}", StringComparer.OrdinalIgnoreCase);
    }

    internal static void Configure(WebApplication app, ApiTokenOptions options)
    {
        if (options.StatefulDomains.Length > 0 && app.Services.GetService<ICorsService>() is not null)
        {
            app.UseCors();
        }

        var header = app.Services.GetRequiredService<IOptions<AntiforgeryOptions>>().Value.HeaderName;
        app.Use((context, next) =>
        {
            var headers = context.Request.Headers;

            if (header is not null && headers.TryGetValue(XsrfHeader, out var token) && IsFirstParty(context.Request, options))
            {
                headers.TryAdd(header, token);
            }

            return next(context);
        });
    }

    /// <summary>Maps an anonymous endpoint that SPAs call before login and after each identity change.</summary>
    public static RouteHandlerBuilder MapCsrfCookie(this Router routes, string path = "/csrf-cookie")
        => routes.Get(path, IssueCookie).AllowAnonymous();

    private static IResult IssueCookie(HttpContext context, ApiTokenOptions options, IAntiforgery csrf, IOptions<AntiforgeryOptions> antiforgery)
    {
        if (!IsFirstParty(context.Request, options))
        {
            return Results.StatusCode(StatusCodes.Status403Forbidden);
        }

        var token = csrf.GetAndStoreTokens(context);
        var cookie = antiforgery.Value.Cookie.Build(context);
        cookie.HttpOnly = false;
        cookie.Domain = options.CsrfCookieDomain;
        cookie.Path = "/";
        context.Response.Cookies.Append(XsrfCookie, token.RequestToken!, cookie);

        return Results.NoContent();
    }
}
