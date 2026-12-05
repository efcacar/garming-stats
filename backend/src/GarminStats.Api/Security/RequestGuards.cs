namespace GarminStats.Api.Security;

/// <summary>
/// Defence-in-depth CSRF protection for the cookie-authenticated API (on top of SameSite=Strict):
/// state-changing requests must carry a custom header (not sendable cross-site without a CORS preflight,
/// and we allow no cross-origin) and, when present, an Origin that matches the request host or an allowed origin.
/// </summary>
public sealed class CsrfGuardMiddleware(RequestDelegate next, IConfiguration config)
{
    public const string HeaderName = "X-Requested-With";
    private static readonly HashSet<string> Safe = new(StringComparer.OrdinalIgnoreCase) { "GET", "HEAD", "OPTIONS" };
    private readonly HashSet<string> _allowedOrigins = (config.GetSection("Security:AllowedOrigins").Get<string[]>() ?? [])
        .Select(o => o.TrimEnd('/')).ToHashSet(StringComparer.OrdinalIgnoreCase);

    public async Task InvokeAsync(HttpContext ctx)
    {
        var path = ctx.Request.Path;
        var guarded = path.StartsWithSegments("/api") && !Safe.Contains(ctx.Request.Method)
                      && !path.StartsWithSegments("/api/external"); // token-authenticated, no cookies
        if (guarded)
        {
            if (!ctx.Request.Headers.TryGetValue(HeaderName, out var h) || h != "XMLHttpRequest")
            {
                await Reject(ctx);
                return;
            }
            var origin = ctx.Request.Headers.Origin.ToString();
            if (origin.Length > 0)
            {
                var self = $"{ctx.Request.Scheme}://{ctx.Request.Host}";
                if (!string.Equals(origin.TrimEnd('/'), self, StringComparison.OrdinalIgnoreCase)
                    && !_allowedOrigins.Contains(origin.TrimEnd('/')))
                {
                    await Reject(ctx);
                    return;
                }
            }
        }
        await next(ctx);
    }

    private static Task Reject(HttpContext ctx)
    {
        ctx.Response.StatusCode = StatusCodes.Status403Forbidden;
        return ctx.Response.WriteAsJsonAsync(new { error = "Petición no permitida." });
    }
}

public sealed class SecurityHeadersMiddleware(RequestDelegate next)
{
    public Task InvokeAsync(HttpContext ctx)
    {
        ctx.Response.OnStarting(() =>
        {
            var h = ctx.Response.Headers;
            h["X-Content-Type-Options"] = "nosniff";
            h["X-Frame-Options"] = "DENY";
            h["Referrer-Policy"] = "no-referrer";
            h["Cross-Origin-Resource-Policy"] = "same-origin";
            h["Content-Security-Policy"] = "default-src 'none'; frame-ancestors 'none'";
            if (ctx.Request.Path.StartsWithSegments("/api"))
            {
                h["Cache-Control"] = "no-store";
                h["Pragma"] = "no-cache";
            }
            return Task.CompletedTask;
        });
        return next(ctx);
    }
}
