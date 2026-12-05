using GarminStats.Api.Data;
using GarminStats.Api.Garmin;
using GarminStats.Api.Security;
using Microsoft.EntityFrameworkCore;

namespace GarminStats.Api.Sync;

public interface IGarminApiFactory
{
    Task<GarminApi?> OpenAsync(Guid userId, CancellationToken ct);
}

/// <summary>Builds a per-user Garmin client from the encrypted tokens, persisting refreshed tokens back (encrypted).</summary>
public sealed class GarminApiFactory(AppDbContext db, ISecretProtector protector, IHttpClientFactory http) : IGarminApiFactory
{
    public const string ClientName = "garmin-api";

    public async Task<GarminApi?> OpenAsync(Guid userId, CancellationToken ct)
    {
        var conn = await db.GarminConnections.AsNoTracking().FirstOrDefaultAsync(c => c.UserId == userId, ct);
        if (conn is null || conn.Status != "connected") return null;
        GarminTokens? tokens;
        try { tokens = GarminTokens.Parse(protector.Unprotect(conn.EncryptedTokens, userId.ToString())); }
        catch (System.Security.Cryptography.CryptographicException) { tokens = null; }
        if (tokens is null)
        {
            await MarkReauthAsync(userId, ct);
            return null;
        }
        return new GarminApi(http.CreateClient(ClientName), tokens, async t =>
        {
            var enc = protector.Protect(t.Serialize(), userId.ToString());
            await db.GarminConnections.Where(c => c.UserId == userId).ExecuteUpdateAsync(s => s.SetProperty(c => c.EncryptedTokens, enc), CancellationToken.None);
        });
    }

    private Task MarkReauthAsync(Guid userId, CancellationToken ct) =>
        db.GarminConnections.Where(c => c.UserId == userId)
            .ExecuteUpdateAsync(s => s.SetProperty(c => c.Status, "reauth_required"), ct);
}
