using System.ComponentModel.DataAnnotations;
using GarminStats.Api.Data;
using GarminStats.Api.Security;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace GarminStats.Api.Endpoints;

public record CreateInvitationRequest([property: Required, StringLength(254)] string Email, bool IsAdmin = false);

/// <summary>Admin-only management of single-use, email-bound, expiring invitations.</summary>
public static class InvitationEndpoints
{
    private static readonly TimeSpan Validity = TimeSpan.FromDays(7);

    public static void MapInvitations(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/invitations").RequireAuthorization().RequireRateLimiting("auth");

        g.MapGet("", async (System.Security.Claims.ClaimsPrincipal principal, AppDbContext db) =>
        {
            if (!await IsAdmin(db, principal)) return Forbidden();
            var now = DateTime.UtcNow;
            var rows = await db.Invitations.OrderByDescending(i => i.CreatedAt).Take(50)
                .Select(i => new { i.Id, i.Email, i.IsAdmin, i.CreatedAt, i.ExpiresAt, i.UsedAt, i.RevokedAt }).ToListAsync();
            return Results.Ok(rows.Select(i => new
            {
                i.Id, i.Email, i.IsAdmin, i.CreatedAt, i.ExpiresAt,
                status = i.UsedAt != null ? "used" : i.RevokedAt != null ? "revoked" : i.ExpiresAt <= now ? "expired" : "pending",
            }));
        });

        g.MapPost("", async (CreateInvitationRequest req, System.Security.Claims.ClaimsPrincipal principal, AppDbContext db) =>
        {
            if (!await IsAdmin(db, principal)) return Forbidden();
            if (Common.Validate(req) is { } invalid) return invalid;
            var email = req.Email.Trim();
            if (!Identifiers.IsValid(email)) return Results.Json(new { error = Identifiers.Invalid }, statusCode: 400);
            var normalized = email.ToUpperInvariant();
            if (await db.Users.AnyAsync(u => u.NormalizedUserName == normalized || u.NormalizedEmail == normalized))
                return Results.Json(new { error = "A user with that email or username already exists." }, statusCode: 409);

            var now = DateTime.UtcNow;
            // One live invitation per email: a new one replaces the previous.
            await db.Invitations.Where(i => i.Email.ToLower() == email.ToLower() && i.UsedAt == null && i.RevokedAt == null)
                .ExecuteUpdateAsync(s => s.SetProperty(i => i.RevokedAt, now));

            var token = Tokens.NewSecret("gi_");
            var inv = new Invitation { TokenHash = Tokens.Hash(token), Email = email, IsAdmin = req.IsAdmin, CreatedByUserId = principal.UserId(), CreatedAt = now, ExpiresAt = now + Validity };
            db.Invitations.Add(inv);
            await db.SaveChangesAsync();
            // The token is returned once and never stored in clear.
            return Results.Ok(new { id = inv.Id, email = inv.Email, isAdmin = inv.IsAdmin, token, expiresAt = inv.ExpiresAt });
        });

        g.MapDelete("/{id:guid}", async (Guid id, System.Security.Claims.ClaimsPrincipal principal, AppDbContext db) =>
        {
            if (!await IsAdmin(db, principal)) return Forbidden();
            var now = DateTime.UtcNow;
            var n = await db.Invitations.Where(i => i.Id == id && i.UsedAt == null && i.RevokedAt == null).ExecuteUpdateAsync(s => s.SetProperty(i => i.RevokedAt, now));
            return n == 0 ? Results.NotFound() : Results.NoContent();
        });
    }

    private static Task<bool> IsAdmin(AppDbContext db, System.Security.Claims.ClaimsPrincipal p)
    {
        var id = p.UserId();
        return db.Users.AnyAsync(u => u.Id == id && u.IsAdmin && !u.IsBlocked);
    }

    private static IResult Forbidden() => Results.Json(new { error = "Only an administrator can manage invitations." }, statusCode: 403);
}
