using System.ComponentModel.DataAnnotations;
using GarminStats.Api.Data;
using GarminStats.Api.Security;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace GarminStats.Api.Endpoints;

public record SetRoleRequest(bool IsAdmin);
public record SetBlockedRequest(bool Blocked);

/// <summary>Admin-only user list and role management. Never exposes Garmin data or credentials.</summary>
public static class UserEndpoints
{
    private const int RoleLock = 727002;

    public static void MapUsers(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/users").RequireAuthorization().RequireRateLimiting("auth");

        g.MapGet("", async (System.Security.Claims.ClaimsPrincipal principal, AppDbContext db) =>
        {
            if (!await IsAdmin(db, principal)) return Forbidden();
            var me = principal.UserId();
            var rows = await db.Users.AsNoTracking().OrderBy(u => u.CreatedAt)
                .Select(u => new { u.Id, Email = u.Email ?? u.UserName, u.UserName, u.DisplayName, u.IsAdmin, u.IsBlocked, u.CreatedAt }).ToListAsync();
            return Results.Ok(rows.Select(u => new { u.Id, u.Email, u.UserName, u.DisplayName, u.IsAdmin, u.IsBlocked, u.CreatedAt, isSelf = u.Id == me }));
        });

        g.MapPut("/{id:guid}/role", async (Guid id, SetRoleRequest req, System.Security.Claims.ClaimsPrincipal principal, AppDbContext db) =>
        {
            if (!await IsAdmin(db, principal)) return Forbidden();

            await using var tx = await db.Database.BeginTransactionAsync();
            await db.Database.ExecuteSqlRawAsync($"SELECT pg_advisory_xact_lock({RoleLock})"); // serialise concurrent role changes
            var target = await db.Users.FirstOrDefaultAsync(u => u.Id == id);
            if (target is null) return Results.NotFound();
            if (target.IsAdmin == req.IsAdmin) return Results.NoContent();

            // There must always be at least one administrator left.
            if (!req.IsAdmin && !await db.Users.AnyAsync(u => u.IsAdmin && !u.IsBlocked && u.Id != id))
                return Results.Json(new { error = "At least one administrator must remain." }, statusCode: 409);

            target.IsAdmin = req.IsAdmin;
            await db.SaveChangesAsync();
            await tx.CommitAsync();
            return Results.NoContent();
        });

        // Issues a single-use password-reset token for the user; the administrator shares the resulting link by any channel.
        g.MapPost("/{id:guid}/reset-link", async (Guid id, System.Security.Claims.ClaimsPrincipal principal, AppDbContext db, UserManager<AppUser> users) =>
        {
            if (!await IsAdmin(db, principal)) return Forbidden();
            var target = await users.FindByIdAsync(id.ToString());
            if (target is null) return Results.NotFound();
            var token = await users.GeneratePasswordResetTokenAsync(target);
            return Results.Ok(new { userName = target.UserName, token, expiresInHours = 24 });
        });

        // Permanently deletes the account and everything stored for it (activities, health data, Garmin tokens, sessions, invitations it created).
        g.MapDelete("/{id:guid}", async (Guid id, System.Security.Claims.ClaimsPrincipal principal, AppDbContext db) =>
        {
            if (!await IsAdmin(db, principal)) return Forbidden();
            if (id == principal.UserId()) return Results.Json(new { error = "You cannot delete your own account from here." }, statusCode: 409);

            await using var tx = await db.Database.BeginTransactionAsync();
            await db.Database.ExecuteSqlRawAsync($"SELECT pg_advisory_xact_lock({RoleLock})");
            var target = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == id);
            if (target is null) return Results.NotFound();
            if (target.IsAdmin && !target.IsBlocked && !await db.Users.AnyAsync(u => u.IsAdmin && !u.IsBlocked && u.Id != id))
                return Results.Json(new { error = "At least one active administrator must remain." }, statusCode: 409);

            await db.Users.Where(u => u.Id == id).ExecuteDeleteAsync(); // every per-user table cascades
            await tx.CommitAsync();
            return Results.NoContent();
        });

        // Blocking cuts access immediately: sessions are revoked and the security stamp rotates, so open access cookies die too.
        g.MapPut("/{id:guid}/blocked", async (Guid id, SetBlockedRequest req, System.Security.Claims.ClaimsPrincipal principal,
            AppDbContext db, UserManager<AppUser> users, SessionService sessions) =>
        {
            if (!await IsAdmin(db, principal)) return Forbidden();
            if (id == principal.UserId()) return Results.Json(new { error = "You cannot block yourself." }, statusCode: 409);

            await using var tx = await db.Database.BeginTransactionAsync();
            await db.Database.ExecuteSqlRawAsync($"SELECT pg_advisory_xact_lock({RoleLock})");
            var target = await db.Users.FirstOrDefaultAsync(u => u.Id == id);
            if (target is null) return Results.NotFound();
            if (target.IsBlocked == req.Blocked) return Results.NoContent();
            if (req.Blocked && target.IsAdmin && !await db.Users.AnyAsync(u => u.IsAdmin && !u.IsBlocked && u.Id != id))
                return Results.Json(new { error = "At least one active administrator must remain." }, statusCode: 409);

            target.IsBlocked = req.Blocked;
            await db.SaveChangesAsync();
            await tx.CommitAsync();
            if (req.Blocked)
            {
                await sessions.RevokeAllAsync(id);
                await users.UpdateSecurityStampAsync(target);
            }
            return Results.NoContent();
        });
    }

    private static Task<bool> IsAdmin(AppDbContext db, System.Security.Claims.ClaimsPrincipal p)
    {
        var id = p.UserId();
        return db.Users.AnyAsync(u => u.Id == id && u.IsAdmin && !u.IsBlocked);
    }

    private static IResult Forbidden() => Results.Json(new { error = "Only an administrator can manage users." }, statusCode: 403);
}
