using GarminStats.Api.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace GarminStats.Api.Security;

public sealed class SessionOptions
{
    public int AccessMinutes { get; init; } = 15;
    public int RefreshDays { get; init; } = 30;          // sliding: renewed on every rotation
    public int MaxSessionDays { get; init; } = 90;       // absolute cap since login
    public int ReuseGraceSeconds { get; init; } = 10;    // tolerate two tabs refreshing at once
}

/// <summary>
/// Short-lived access cookie (15 min) + long-lived rotating refresh cookie. Both are HttpOnly/Strict cookies, so
/// scripts (and therefore XSS) can never read either token; the refresh cookie is scoped to /api/auth only.
/// </summary>
public sealed class SessionService(AppDbContext db, SignInManager<AppUser> signIn, UserManager<AppUser> users, IWebHostEnvironment env, IConfiguration cfg)
{
    public SessionOptions Options { get; } = new()
    {
        AccessMinutes = cfg.GetValue("Security:AccessMinutes", 15),
        RefreshDays = cfg.GetValue("Security:RefreshDays", 30),
        MaxSessionDays = cfg.GetValue("Security:MaxSessionDays", 90),
        ReuseGraceSeconds = cfg.GetValue("Security:RefreshReuseGraceSeconds", 10),
    };

    public string RefreshCookieName => env.IsDevelopment() ? "gs_refresh" : "__Secure-gs_refresh";
    private const string RefreshPath = "/api/auth";

    /// <summary>Signs the user in (access cookie) and starts a new refresh-token family.</summary>
    public async Task StartAsync(HttpContext ctx, AppUser user)
    {
        await signIn.SignInAsync(user, isPersistent: true);
        var now = DateTime.UtcNow;
        await IssueAsync(ctx, user.Id, Guid.NewGuid(), now);
    }

    public enum RefreshResult { Ok, Invalid }

    public async Task<(RefreshResult, AppUser?)> RefreshAsync(HttpContext ctx)
    {
        if (!TryParse(ctx.Request.Cookies[RefreshCookieName], out var id, out var secret)) return Fail(ctx);
        var token = await db.RefreshTokens.FirstOrDefaultAsync(t => t.Id == id);
        if (token is null || !Tokens.FixedTimeEquals(token.TokenHash, Tokens.Hash(secret))) return Fail(ctx);

        var now = DateTime.UtcNow;
        if (token.RevokedAt is not null || token.ExpiresAt <= now || token.FamilyStartedAt.AddDays(Options.MaxSessionDays) <= now)
            return Fail(ctx);

        if (token.UsedAt is not null)
        {
            var withinGrace = now - token.UsedAt.Value <= TimeSpan.FromSeconds(Options.ReuseGraceSeconds);
            if (!withinGrace)
            {
                // A rotated token came back late: assume it was stolen. Kill the whole family.
                await RevokeFamilyAsync(token.FamilyId);
                return Fail(ctx);
            }
            // Benign race (another tab just rotated it): refresh the access cookie only; the browser already holds the new refresh cookie.
            var raceUser = await users.FindByIdAsync(token.UserId.ToString());
            if (raceUser is null || raceUser.IsBlocked || await users.IsLockedOutAsync(raceUser)) return Fail(ctx);
            await signIn.SignInAsync(raceUser, isPersistent: true);
            return (RefreshResult.Ok, raceUser);
        }

        var user = await users.FindByIdAsync(token.UserId.ToString());
        if (user is null || user.IsBlocked || await users.IsLockedOutAsync(user)) return Fail(ctx);

        // Atomic claim: only one concurrent request can mark the token as used.
        var claimed = await db.RefreshTokens.Where(t => t.Id == token.Id && t.UsedAt == null).ExecuteUpdateAsync(s => s.SetProperty(t => t.UsedAt, now));
        if (claimed == 0) return Fail(ctx);

        await signIn.SignInAsync(user, isPersistent: true);
        await IssueAsync(ctx, user.Id, token.FamilyId, token.FamilyStartedAt);
        return (RefreshResult.Ok, user);
    }

    /// <summary>Logout: revoke this session's whole family and clear both cookies.</summary>
    public async Task EndAsync(HttpContext ctx)
    {
        if (TryParse(ctx.Request.Cookies[RefreshCookieName], out var id, out _))
        {
            var familyId = await db.RefreshTokens.Where(t => t.Id == id).Select(t => (Guid?)t.FamilyId).FirstOrDefaultAsync();
            if (familyId is { } f) await RevokeFamilyAsync(f);
        }
        ClearRefreshCookie(ctx);
        await signIn.SignOutAsync();
    }

    /// <summary>After a password change every refresh token of the user dies; the caller then starts a fresh session.</summary>
    public Task RevokeAllAsync(Guid userId) =>
        db.RefreshTokens.Where(t => t.UserId == userId && t.RevokedAt == null).ExecuteUpdateAsync(s => s.SetProperty(t => t.RevokedAt, DateTime.UtcNow));

    private Task RevokeFamilyAsync(Guid familyId) =>
        db.RefreshTokens.Where(t => t.FamilyId == familyId && t.RevokedAt == null).ExecuteUpdateAsync(s => s.SetProperty(t => t.RevokedAt, DateTime.UtcNow));

    private async Task IssueAsync(HttpContext ctx, Guid userId, Guid familyId, DateTime familyStartedAt)
    {
        var now = DateTime.UtcNow;
        var secret = Tokens.NewSecret();
        var ua = ctx.Request.Headers.UserAgent.ToString();
        var token = new RefreshToken
        {
            UserId = userId, FamilyId = familyId, TokenHash = Tokens.Hash(secret), CreatedAt = now, FamilyStartedAt = familyStartedAt,
            ExpiresAt = Min(now.AddDays(Options.RefreshDays), familyStartedAt.AddDays(Options.MaxSessionDays)),
            UserAgent = ua.Length > 200 ? ua[..200] : ua,
        };
        db.RefreshTokens.Add(token);
        // Housekeeping: drop this user's long-dead tokens.
        await db.RefreshTokens.Where(t => t.UserId == userId && t.ExpiresAt < now.AddDays(-7)).ExecuteDeleteAsync();
        await db.SaveChangesAsync();
        ctx.Response.Cookies.Append(RefreshCookieName, $"{token.Id:N}.{secret}", new CookieOptions
        {
            HttpOnly = true, SameSite = SameSiteMode.Strict, Secure = !env.IsDevelopment() || ctx.Request.IsHttps,
            Path = RefreshPath, Expires = token.ExpiresAt, IsEssential = true,
        });
    }

    private (RefreshResult, AppUser?) Fail(HttpContext ctx) { ClearRefreshCookie(ctx); return (RefreshResult.Invalid, null); }

    private void ClearRefreshCookie(HttpContext ctx) =>
        ctx.Response.Cookies.Delete(RefreshCookieName, new CookieOptions { Path = RefreshPath, HttpOnly = true, SameSite = SameSiteMode.Strict, Secure = !env.IsDevelopment() || ctx.Request.IsHttps });

    private static bool TryParse(string? cookie, out Guid id, out string secret)
    {
        id = default; secret = "";
        if (string.IsNullOrEmpty(cookie) || cookie.Length > 200) return false;
        var dot = cookie.IndexOf('.');
        if (dot != 32 || !Guid.TryParseExact(cookie[..dot], "N", out id)) return false;
        secret = cookie[(dot + 1)..];
        return secret.Length > 0;
    }

    private static DateTime Min(DateTime a, DateTime b) => a < b ? a : b;
}
