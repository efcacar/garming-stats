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
    [property: Required, StringLength(128, MinimumLength = 8, ErrorMessage = "The password must be between 8 and 128 characters.")] string NewPassword);

// "Email" carries the account identifier: an email address or a username.
public record RegisterRequest(
    [property: Required, StringLength(254)] string Email,
    [property: Required, StringLength(128, MinimumLength = 8, ErrorMessage = "The password must be between 8 and 128 characters.")] string Password,
    [property: StringLength(100)] string? DisplayName,
    [property: StringLength(100)] string? InviteToken,
    [property: RegularExpression("^(es|en|ca)$")] string? Language = null);

/// <summary>Null = unchanged. Email "" removes it. Changing the username or email needs the current password.</summary>
public record UpdateProfileRequest(
    [property: StringLength(100)] string? DisplayName,
    [property: StringLength(50)] string? UserName = null,
    [property: StringLength(254)] string? Email = null,
    [property: StringLength(128)] string? CurrentPassword = null);

public record ResetPasswordRequest(
    [property: Required, StringLength(254)] string UserName,
    [property: Required, StringLength(2000)] string Token,
    [property: Required, StringLength(128, MinimumLength = 8, ErrorMessage = "The password must be between 8 and 128 characters.")] string NewPassword);

public record InviteCheckRequest([property: Required, StringLength(100)] string Token);

public static class AuthEndpoints
{
    private const string InvalidInvite = "Invalid or expired invitation.";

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
            if (!Identifiers.IsValid(email)) return Results.Json(new { error = Identifiers.Invalid }, statusCode: 400);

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

            var norm = email.ToUpperInvariant();
            if (await db.Users.AnyAsync(u => u.NormalizedUserName == norm || u.NormalizedEmail == norm))
                return Results.Json(new { error = "The account could not be created." }, statusCode: 400);

            var user = new AppUser { UserName = email, Email = Identifiers.IsEmail(email) ? email : null, DisplayName = req.DisplayName?.Trim(), IsAdmin = first || invitation?.IsAdmin == true };
            var result = await users.CreateAsync(user, req.Password);
            if (!result.Succeeded)
            {
                var errors = result.Errors.Where(e => !e.Code.StartsWith("Duplicate")).Select(e => e.Description).ToArray();
                return errors.Length == 0
                    ? Results.Json(new { error = "The account could not be created." }, statusCode: 400)
                    : Results.ValidationProblem(new Dictionary<string, string[]> { ["password"] = errors });
            }
            db.UserSettings.Add(new UserSettings { UserId = user.Id, Language = req.Language ?? "es" });
            if (invitation is not null) { invitation.UsedAt = DateTime.UtcNow; invitation.UsedByUserId = user.Id; }
            await db.SaveChangesAsync();
            await tx.CommitAsync();

            await sessions.StartAsync(ctx, user);
            return Results.Ok(ToDto(user));
        });

        g.MapPost("/login", async (LoginRequest req, HttpContext ctx, UserManager<AppUser> users, SignInManager<AppUser> signIn, SessionService sessions) =>
        {
            if (Common.Validate(req) is { } invalid) return invalid;
            var user = await users.FindByNameAsync(req.Email.Trim()) ?? (Identifiers.IsEmail(req.Email) ? await users.FindByEmailAsync(req.Email.Trim()) : null);
            // Same response for unknown user / bad password; lockout applies after repeated failures.
            if (user is null)
            {
                users.PasswordHasher.HashPassword(new AppUser(), req.Password); // equalise timing
                return Results.Json(new { error = "Incorrect credentials." }, statusCode: 401);
            }
            var result = await signIn.CheckPasswordSignInAsync(user, req.Password, lockoutOnFailure: true);
            if (result.IsLockedOut) return Results.Json(new { error = "Too many attempts. Try again later." }, statusCode: 429);
            if (!result.Succeeded) return Results.Json(new { error = "Incorrect credentials." }, statusCode: 401);
            if (user.IsBlocked) return Results.Json(new { error = "Your account is blocked. Contact an administrator." }, statusCode: 403);
            await sessions.StartAsync(ctx, user);
            return Results.Ok(ToDto(user));
        });

        // Always answers 204 so it cannot be used to discover which emails have an account.
        g.MapPost("/reset-password", async (ResetPasswordRequest req, UserManager<AppUser> users, SessionService sessions) =>
        {
            if (Common.Validate(req) is { } invalid) return invalid;
            var user = await users.FindByNameAsync(req.UserName.Trim());
            var result = user is null ? IdentityResult.Failed(users.ErrorDescriber.InvalidToken()) : await users.ResetPasswordAsync(user, req.Token, req.NewPassword);
            if (!result.Succeeded)
            {
                if (user is null || result.Errors.Any(e => e.Code == "InvalidToken"))
                    return Results.Json(new { error = "The link is invalid or has expired. Ask an administrator for a new one." }, statusCode: 400);
                return Results.ValidationProblem(new Dictionary<string, string[]> { ["password"] = result.Errors.Select(e => e.Description).ToArray() });
            }
            await users.SetLockoutEndDateAsync(user!, null);
            await users.ResetAccessFailedCountAsync(user!);
            await sessions.RevokeAllAsync(user!.Id); // every device must sign in again with the new password
            return Results.NoContent();
        });

        // Exchanges the HttpOnly refresh cookie for a fresh access cookie and a rotated refresh cookie.
        g.MapPost("/refresh", async (HttpContext ctx, SessionService sessions) =>
        {
            var (result, user) = await sessions.RefreshAsync(ctx);
            return result == SessionService.RefreshResult.Ok ? Results.Ok(ToDto(user!)) : Results.Json(new { error = "Session expired." }, statusCode: 401);
        });

        g.MapPost("/logout", async (HttpContext ctx, SessionService sessions) =>
        {
            await sessions.EndAsync(ctx);
            return Results.NoContent();
        });

        var authed = g.MapGroup("").RequireAuthorization();

        // Browser-side settings that deployments configure at runtime (no rebuild needed). The CARTO basemap key is public by nature.
        authed.MapGet("/client-config", (IConfiguration config) =>
            Results.Ok(new { cartoKey = config["Maps:CartoKey"]?.Trim() is { Length: > 0 } k ? k : null }));

        authed.MapGet("/me", async (System.Security.Claims.ClaimsPrincipal principal, UserManager<AppUser> users) =>
        {
            var user = await users.GetUserAsync(principal);
            return user is null ? Results.Unauthorized() : Results.Ok(ToDto(user));
        });

        authed.MapPut("/profile", async (UpdateProfileRequest req, System.Security.Claims.ClaimsPrincipal principal, UserManager<AppUser> users, AppDbContext db) =>
        {
            if (Common.Validate(req) is { } invalid) return invalid;
            var user = await users.GetUserAsync(principal);
            if (user is null) return Results.Unauthorized();

            var newUserName = req.UserName?.Trim();
            var newEmail = req.Email?.Trim();
            var userNameChanged = !string.IsNullOrEmpty(newUserName) && !string.Equals(newUserName, user.UserName, StringComparison.Ordinal);
            var emailChanged = newEmail is not null && !string.Equals(newEmail, user.Email ?? "", StringComparison.OrdinalIgnoreCase);

            if (userNameChanged || emailChanged)
            {
                // Login handles are what protect the account (and password recovery): re-check the password.
                if (string.IsNullOrEmpty(req.CurrentPassword) || !await users.CheckPasswordAsync(user, req.CurrentPassword))
                    return Results.Json(new { error = "The current password is incorrect." }, statusCode: 403);
            }
            if (userNameChanged)
            {
                if (!Identifiers.IsPlainUserName(newUserName!)) return Results.Json(new { error = Identifiers.InvalidUserName }, statusCode: 400);
                user.UserName = newUserName;
            }
            if (emailChanged)
            {
                if (newEmail!.Length == 0) user.Email = null;
                else if (!Identifiers.IsValidEmail(newEmail)) return Results.Json(new { error = "Enter a valid email." }, statusCode: 400);
                else user.Email = newEmail;
            }
            if (userNameChanged || emailChanged)
            {
                // The login identifier (username or email) must be unique across both fields.
                foreach (var handle in new[] { userNameChanged ? user.UserName : null, emailChanged ? user.Email : null }.OfType<string>())
                {
                    var n = handle.ToUpperInvariant();
                    if (await db.Users.AnyAsync(u => u.Id != user.Id && (u.NormalizedUserName == n || u.NormalizedEmail == n)))
                        return Results.Json(new { error = "That username or email is already in use." }, statusCode: 409);
                }
            }
            user.DisplayName = req.DisplayName is null ? user.DisplayName : string.IsNullOrWhiteSpace(req.DisplayName) ? null : req.DisplayName.Trim();
            var result = await users.UpdateAsync(user);
            return result.Succeeded ? Results.Ok(ToDto(user)) : Results.Json(new { error = "The changes could not be saved." }, statusCode: 400);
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

    private static object ToDto(AppUser u) => new { id = u.Id, email = u.Email ?? u.UserName, userName = u.UserName, emailAddress = u.Email, displayName = u.DisplayName, isAdmin = u.IsAdmin };
}
