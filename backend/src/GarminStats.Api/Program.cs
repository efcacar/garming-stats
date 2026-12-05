using System.Threading.RateLimiting;
using GarminStats.Api.Data;
using GarminStats.Api.Endpoints;
using GarminStats.Api.Garmin;
using GarminStats.Api.Sync;
using GarminStats.Api.Security;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddDbContext<AppDbContext>(o =>
    o.UseNpgsql(builder.Configuration.GetConnectionString("Default")
                ?? throw new InvalidOperationException("Missing ConnectionStrings__Default.")));

builder.Services.AddSingleton<ISecretProtector, SecretProtector>();
builder.Services.AddScoped<SessionService>();
builder.Services.Configure<DataProtectionTokenProviderOptions>(o => o.TokenLifespan = TimeSpan.FromHours(24)); // password-reset links issued by an administrator
builder.Services.AddDbDataProtection();

// Garmin data API: fixed Garmin hosts only, no redirects (the Bearer token must never follow a redirect elsewhere).
builder.Services.AddHttpClient(GarminApiFactory.ClientName, c => { c.Timeout = TimeSpan.FromSeconds(60); })
    .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler { AllowAutoRedirect = false, UseCookies = false, PooledConnectionLifetime = TimeSpan.FromMinutes(5) });
// Internal login microservice: reachable only on the private network, authenticated with a shared secret.
builder.Services.AddHttpClient<IGarminAuthClient, GarminAuthClient>(c =>
{
    var url = builder.Configuration["GarminAuth:Url"] ?? throw new InvalidOperationException("Missing GarminAuth__Url.");
    var secret = builder.Configuration["GarminAuth:Secret"];
    if (string.IsNullOrWhiteSpace(secret) || secret.Length < 32) throw new InvalidOperationException("GarminAuth__Secret must be at least 32 characters.");
    c.BaseAddress = new Uri(url.TrimEnd('/') + "/");
    c.DefaultRequestHeaders.Add("X-Internal-Secret", secret);
    c.Timeout = TimeSpan.FromSeconds(120); // Garmin login adds deliberate anti-WAF delays
}).ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler { AllowAutoRedirect = false });
builder.Services.AddScoped<IGarminApiFactory, GarminApiFactory>();
builder.Services.AddScoped<SyncService>();
builder.Services.AddSingleton<PendingMfa>();
builder.Services.AddSingleton<SyncCoordinator>();
builder.Services.AddSingleton<ISyncQueue>(sp => sp.GetRequiredService<SyncCoordinator>());
builder.Services.AddHostedService(sp => sp.GetRequiredService<SyncCoordinator>());

builder.Services.AddIdentityCore<AppUser>(o =>
{
    o.User.RequireUniqueEmail = false;   // accounts without email exist; UserName is unique (= the email for email accounts)
    o.Password.RequiredLength = 8;           // length over composition rules (NIST 800-63B)
    o.Password.RequireDigit = false;
    o.Password.RequireLowercase = false;
    o.Password.RequireUppercase = false;
    o.Password.RequireNonAlphanumeric = false;
    o.Lockout.MaxFailedAccessAttempts = 5;
    o.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
    o.Lockout.AllowedForNewUsers = true;
}).AddEntityFrameworkStores<AppDbContext>().AddSignInManager().AddDefaultTokenProviders();

builder.Services.Configure<SecurityStampValidatorOptions>(o => o.ValidationInterval = TimeSpan.FromMinutes(1));

var secureCookie = builder.Environment.IsDevelopment() ? CookieSecurePolicy.SameAsRequest : CookieSecurePolicy.Always;
builder.Services.AddAuthentication(IdentityConstants.ApplicationScheme).AddIdentityCookies(o =>
    o.ApplicationCookie?.Configure(c =>
    {
        c.Cookie.Name = builder.Environment.IsDevelopment() ? "gs_session" : "__Host-gs_session";
        c.Cookie.HttpOnly = true;
        c.Cookie.SameSite = SameSiteMode.Strict;
        c.Cookie.SecurePolicy = secureCookie;
        c.Cookie.Path = "/";
        // Short-lived: the long-lived part is the rotating refresh token (see SessionService).
        c.ExpireTimeSpan = TimeSpan.FromMinutes(builder.Configuration.GetValue("Security:AccessMinutes", 15));
        c.SlidingExpiration = false;
        // API: never redirect to a login page.
        c.Events.OnRedirectToLogin = ctx => { ctx.Response.StatusCode = 401; return Task.CompletedTask; };
        c.Events.OnRedirectToAccessDenied = ctx => { ctx.Response.StatusCode = 403; return Task.CompletedTask; };
    }));
builder.Services.AddAuthorization();

builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    o.AddPolicy("auth", ctx => RateLimitPartition.GetFixedWindowLimiter(
        ctx.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = builder.Configuration.GetValue("Security:AuthRateLimitPerMinute", 10), Window = TimeSpan.FromMinutes(1) }));
    // Garmin locks accounts after repeated failed logins: keep this tight, per authenticated user.
    o.AddPolicy("garmin-login", ctx => RateLimitPartition.GetFixedWindowLimiter(
        ctx.User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value ?? ctx.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 5, Window = TimeSpan.FromMinutes(10) }));
    o.AddPolicy("sync", ctx => RateLimitPartition.GetFixedWindowLimiter(
        ctx.User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value ?? "anon",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 20, Window = TimeSpan.FromMinutes(5) }));
    o.AddPolicy("external", ctx => RateLimitPartition.GetFixedWindowLimiter(
        ctx.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 12, Window = TimeSpan.FromMinutes(1) }));
});

if (builder.Configuration.GetValue<bool>("Security:TrustForwardedHeaders"))
{
    // Only enable behind a trusted reverse proxy that overwrites X-Forwarded-*.
    builder.Services.Configure<ForwardedHeadersOptions>(o =>
    {
        o.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto | ForwardedHeaders.XForwardedHost;
        o.KnownIPNetworks.Clear();
        o.KnownProxies.Clear();
    });
}

builder.Services.AddHealthChecks();

var app = builder.Build();

if (builder.Configuration.GetValue<bool>("Security:TrustForwardedHeaders")) app.UseForwardedHeaders();
if (!app.Environment.IsDevelopment()) app.UseHsts();

app.UseMiddleware<SecurityHeadersMiddleware>();
app.UseMiddleware<CsrfGuardMiddleware>();
app.UseAuthentication();
app.UseRateLimiter(); // after auth so per-user partitions see the authenticated user
app.UseAuthorization();

app.MapHealthChecks("/health");
app.MapAuth();
app.MapInvitations();
app.MapUsers();
app.MapSettings();
app.MapGarmin();

if (builder.Configuration.GetValue("Database:MigrateOnStartup", true))
{
    using var scope = app.Services.CreateScope();
    await scope.ServiceProvider.GetRequiredService<AppDbContext>().Database.MigrateAsync();
}

app.Run();

public partial class Program;
