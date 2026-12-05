using System.ComponentModel.DataAnnotations;
using GarminStats.Api.Data;
using GarminStats.Api.Security;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace GarminStats.Api.Endpoints;

public record LoginRequest(
    [property: Required, StringLength(254)] string Email,
    [property: Required, StringLength(128)] string Password);

public record ChangePasswordRequest(
    [property: Required, StringLength(128)] string CurrentPassword,
    [property: Required, StringLength(128, MinimumLength = 12, ErrorMessage = "La contraseña debe tener entre 12 y 128 caracteres.")] string NewPassword);

public record RegisterRequest(
    [property: Required, EmailAddress, StringLength(254)] string Email,
    [property: Required, StringLength(128, MinimumLength = 12, ErrorMessage = "La contraseña debe tener entre 12 y 128 caracteres.")] string Password,
    [property: StringLength(100)] string? DisplayName,
    [property: StringLength(100)] string? InviteToken);

public record InviteCheckRequest([property: Required, StringLength(100)] string Token);

public static class AuthEndpoints
{
    private const string InvalidInvite = "Invitación no válida o caducada.";

    public static void MapAuth(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/auth").RequireRateLimiting("auth");

        // Only the very first account of an instance can be created without an invitation.
        g.MapGet("/config", async (AppDbContext db) => Results.Ok(new { bootstrap = !await db.Users.AnyAsync() }));

        // Lets the sign-up page pre-fill the invited email. Same generic answer for unknown/used/expired tokens.
        g.MapPost("/invitation/check", async (InviteCheckRequest req, AppDbContext db) =>
        {
            if (Common.Validate(req) is { } invalid) return invalid;
            var inv = await FindUsable(db, req.Token);
            return inv is null ? Results.Json(new { error = InvalidInvite }, statusCode: 404) : Results.Ok(new { email = inv.Email });
        });

        g.MapPost("/register", async (RegisterRequest req, HttpContext ctx, UserManager<AppUser> users, AppDbContext db, SessionService sessions) =>
        {
            if (Common.Validate(req) is { } invalid) return invalid;
            var email = req.Email.Trim();

            await using var tx = await db.Database.BeginTransactionAsync();
            await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(727001)"); // serialise the "first account" check
            var first = !await db.Users.AnyAsync();

            Invitation? invitation = null;
            if (!first)
            {
                invitation = string.IsNullOrWhiteSpace(req.InviteToken) ? null : await FindUsable(db, req.InviteToken);
                if (invitation is null || !string.Equals(invitation.Email, email, StringComparison.OrdinalIgnoreCase))
                    return Results.Json(new { error = InvalidInvite }, statusCode: 403);
            }

            var user = new AppUser { UserName = email, Email = email, DisplayName = req.DisplayName?.Trim(), IsAdmin = first };
            var result = await users.CreateAsync(user, req.Password);
            if (!result.Succeeded)
            {
                var errors = result.Errors.Where(e => !e.Code.StartsWith("Duplicate")).Select(e => e.Description).ToArray();
                return errors.Length == 0
                    ? Results.Json(new { error = "No se pudo crear la cuenta." }, statusCode: 400)
                    : Results.ValidationProblem(new Dictionary<string, string[]> { ["password"] = errors });
            }
            db.UserSettings.Add(new UserSettings { UserId = user.Id });
            if (invitation is not null) { invitation.UsedAt = DateTime.UtcNow; invitation.UsedByUserId = user.Id; }
            await db.SaveChangesAsync();
            await tx.CommitAsync();

            await sessions.StartAsync(ctx, user);
            return Results.Ok(ToDto(user));
        });

        g.MapPost("/login", async (LoginRequest req, HttpContext ctx, UserManager<AppUser> users, SignInManager<AppUser> signIn, SessionService sessions) =>
        {
            if (Common.Validate(req) is { } invalid) return invalid;
            var user = await users.FindByEmailAsync(req.Email.Trim());
            // Same response for unknown user / bad password; lockout applies after repeated failures.
            if (user is null)
            {
                users.PasswordHasher.HashPassword(new AppUser(), req.Password); // equalise timing
                return Results.Json(new { error = "Credenciales incorrectas." }, statusCode: 401);
            }
            var result = await signIn.CheckPasswordSignInAsync(user, req.Password, lockoutOnFailure: true);
            if (result.IsLockedOut) return Results.Json(new { error = "Demasiados intentos. Inténtalo más tarde." }, statusCode: 429);
            if (!result.Succeeded) return Results.Json(new { error = "Credenciales incorrectas." }, statusCode: 401);
            await sessions.StartAsync(ctx, user);
            return Results.Ok(ToDto(user));
        });

        // Exchanges the HttpOnly refresh cookie for a fresh access cookie and a rotated refresh cookie.
        g.MapPost("/refresh", async (HttpContext ctx, SessionService sessions) =>
        {
            var (result, user) = await sessions.RefreshAsync(ctx);
            return result == SessionService.RefreshResult.Ok ? Results.Ok(ToDto(user!)) : Results.Json(new { error = "Sesión caducada." }, statusCode: 401);
        });

        g.MapPost("/logout", async (HttpContext ctx, SessionService sessions) =>
        {
            await sessions.EndAsync(ctx);
            return Results.NoContent();
        });

        var authed = g.MapGroup("").RequireAuthorization();

        authed.MapGet("/me", async (System.Security.Claims.ClaimsPrincipal principal, UserManager<AppUser> users) =>
        {
            var user = await users.GetUserAsync(principal);
            return user is null ? Results.Unauthorized() : Results.Ok(ToDto(user));
        });

        authed.MapPost("/change-password", async (ChangePasswordRequest req, HttpContext ctx, System.Security.Claims.ClaimsPrincipal principal,
            UserManager<AppUser> users, SessionService sessions) =>
        {
            if (Common.Validate(req) is { } invalid) return invalid;
            var user = await users.GetUserAsync(principal);
            if (user is null) return Results.Unauthorized();
            var result = await users.ChangePasswordAsync(user, req.CurrentPassword, req.NewPassword);
            if (!result.Succeeded)
                return Results.ValidationProblem(new Dictionary<string, string[]> { ["password"] = result.Errors.Select(e => e.Description).ToArray() });
            // The security stamp rotated (other access cookies die within a minute); also kill every refresh token, then keep this device signed in.
            await sessions.RevokeAllAsync(user.Id);
            await sessions.StartAsync(ctx, user);
            return Results.NoContent();
        });
    }

    internal static Task<Invitation?> FindUsable(AppDbContext db, string token)
    {
        var hash = Tokens.Hash(token.Trim());
        var now = DateTime.UtcNow;
        return db.Invitations.FirstOrDefaultAsync(i => i.TokenHash == hash && i.UsedAt == null && i.RevokedAt == null && i.ExpiresAt > now);
    }

    private static object ToDto(AppUser u) => new { id = u.Id, email = u.Email, displayName = u.DisplayName, isAdmin = u.IsAdmin };
}
