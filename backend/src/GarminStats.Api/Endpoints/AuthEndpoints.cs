using System.ComponentModel.DataAnnotations;
using GarminStats.Api.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace GarminStats.Api.Endpoints;

public record RegisterRequest(
    [property: Required, EmailAddress, StringLength(254)] string Email,
    [property: Required, StringLength(128, MinimumLength = 12, ErrorMessage = "La contraseña debe tener entre 12 y 128 caracteres.")] string Password,
    [property: StringLength(100)] string? DisplayName);

public record LoginRequest(
    [property: Required, StringLength(254)] string Email,
    [property: Required, StringLength(128)] string Password);

public record ChangePasswordRequest(
    [property: Required, StringLength(128)] string CurrentPassword,
    [property: Required, StringLength(128, MinimumLength = 12, ErrorMessage = "La contraseña debe tener entre 12 y 128 caracteres.")] string NewPassword);

public static class AuthEndpoints
{
    public static void MapAuth(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/auth").RequireRateLimiting("auth");

        g.MapGet("/config", async (AppDbContext db, IConfiguration cfg) =>
            Results.Ok(new { registrationOpen = await RegistrationOpen(db, cfg) }));

        g.MapPost("/register", async (RegisterRequest req, UserManager<AppUser> users, SignInManager<AppUser> signIn,
            AppDbContext db, IConfiguration cfg) =>
        {
            if (Common.Validate(req) is { } invalid) return invalid;
            if (!await RegistrationOpen(db, cfg)) return Results.Json(new { error = "El registro está cerrado." }, statusCode: 403);

            var user = new AppUser { UserName = req.Email.Trim(), Email = req.Email.Trim(), DisplayName = req.DisplayName?.Trim() };
            var result = await users.CreateAsync(user, req.Password);
            if (!result.Succeeded)
            {
                // Do not reveal whether the email is already registered.
                var errors = result.Errors.Where(e => !e.Code.StartsWith("Duplicate")).Select(e => e.Description).ToArray();
                return errors.Length == 0
                    ? Results.Json(new { error = "No se pudo crear la cuenta." }, statusCode: 400)
                    : Results.ValidationProblem(new Dictionary<string, string[]> { ["password"] = errors });
            }
            db.UserSettings.Add(new UserSettings { UserId = user.Id });
            await db.SaveChangesAsync();
            await signIn.SignInAsync(user, isPersistent: true);
            return Results.Ok(ToDto(user));
        });

        g.MapPost("/login", async (LoginRequest req, UserManager<AppUser> users, SignInManager<AppUser> signIn) =>
        {
            if (Common.Validate(req) is { } invalid) return invalid;
            var user = await users.FindByEmailAsync(req.Email.Trim());
            // Same response for unknown user / bad password; lockout applies after repeated failures.
            if (user is null)
            {
                users.PasswordHasher.HashPassword(new AppUser(), req.Password); // equalise timing
                return Results.Json(new { error = "Credenciales incorrectas." }, statusCode: 401);
            }
            var result = await signIn.PasswordSignInAsync(user, req.Password, isPersistent: true, lockoutOnFailure: true);
            if (result.IsLockedOut) return Results.Json(new { error = "Demasiados intentos. Inténtalo más tarde." }, statusCode: 429);
            if (!result.Succeeded) return Results.Json(new { error = "Credenciales incorrectas." }, statusCode: 401);
            return Results.Ok(ToDto(user));
        });

        g.MapPost("/logout", async (SignInManager<AppUser> signIn) =>
        {
            await signIn.SignOutAsync();
            return Results.NoContent();
        });

        var authed = g.MapGroup("").RequireAuthorization();

        authed.MapGet("/me", async (System.Security.Claims.ClaimsPrincipal principal, UserManager<AppUser> users) =>
        {
            var user = await users.GetUserAsync(principal);
            return user is null ? Results.Unauthorized() : Results.Ok(ToDto(user));
        });

        authed.MapPost("/change-password", async (ChangePasswordRequest req, System.Security.Claims.ClaimsPrincipal principal,
            UserManager<AppUser> users, SignInManager<AppUser> signIn) =>
        {
            if (Common.Validate(req) is { } invalid) return invalid;
            var user = await users.GetUserAsync(principal);
            if (user is null) return Results.Unauthorized();
            var result = await users.ChangePasswordAsync(user, req.CurrentPassword, req.NewPassword);
            if (!result.Succeeded)
                return Results.ValidationProblem(new Dictionary<string, string[]> { ["password"] = result.Errors.Select(e => e.Description).ToArray() });
            // ChangePassword rotates the security stamp, invalidating every other session; keep this one.
            await signIn.RefreshSignInAsync(user);
            return Results.NoContent();
        });
    }

    private static object ToDto(AppUser u) => new { id = u.Id, email = u.Email, displayName = u.DisplayName };

    /// <summary>Open registration is opt-in; the very first account can always be created to bootstrap the instance.</summary>
    private static async Task<bool> RegistrationOpen(AppDbContext db, IConfiguration cfg) =>
        cfg.GetValue<bool>("Security:AllowRegistration") || !await db.Users.AnyAsync();
}
