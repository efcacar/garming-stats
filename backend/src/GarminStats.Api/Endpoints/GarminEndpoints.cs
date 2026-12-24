using System.ComponentModel.DataAnnotations;
using System.Collections.Concurrent;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using GarminStats.Api.Data;
using GarminStats.Api.Garmin;
using GarminStats.Api.Security;
using GarminStats.Api.Sync;
using Microsoft.EntityFrameworkCore;

namespace GarminStats.Api.Endpoints;

public record ConnectRequest(
    [property: Required, EmailAddress, StringLength(254)] string Email,
    [property: Required, StringLength(256)] string Password);
public record MfaRequest(
    [property: Required, StringLength(100, MinimumLength = 10)] string SessionId,
    [property: Required, RegularExpression("^[0-9A-Za-z]{4,12}$")] string Code);

/// <summary>Binds a pending MFA login to the user who started it, so a session id cannot be used by someone else.</summary>
public sealed class PendingMfa
{
    private readonly ConcurrentDictionary<string, (Guid user, DateTime expires)> _map = new();
    public void Add(string sessionId, Guid user) { Purge(); _map[sessionId] = (user, DateTime.UtcNow.AddMinutes(5)); }
    public bool Owns(string sessionId, Guid user) => _map.TryGetValue(sessionId, out var v) && v.user == user && v.expires > DateTime.UtcNow;
    public void Remove(string sessionId) => _map.TryRemove(sessionId, out _);
    private void Purge() { foreach (var kv in _map.Where(kv => kv.Value.expires < DateTime.UtcNow)) _map.TryRemove(kv.Key, out _); }
}

public static class GarminEndpoints
{
    public static void MapGarmin(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api").RequireAuthorization();

        // ---- Garmin connection ---------------------------------------------------------------------------------------
        g.MapGet("/garmin", async (ClaimsPrincipal user, AppDbContext db) =>
        {
            var c = await db.GarminConnections.AsNoTracking().FirstOrDefaultAsync(x => x.UserId == user.UserId());
            return Results.Ok(c is null
                ? new { connected = false, status = "disconnected", displayName = (string?)null, lastSyncAt = (DateTime?)null, lastError = (string?)null, syncing = false }
                : new { connected = c.Status == "connected", status = c.Status, displayName = c.GarminDisplayName, lastSyncAt = c.LastSyncAt, lastError = c.LastSyncError, syncing = c.SyncRunning });
        });

        g.MapPost("/garmin/connect", async (ConnectRequest req, ClaimsPrincipal user, IGarminAuthClient auth, PendingMfa pending,
            AppDbContext db, ISecretProtector protector, IHttpClientFactory http, CancellationToken ct) =>
        {
            if (Common.Validate(req) is { } invalid) return invalid;
            try
            {
                var result = await auth.LoginAsync(req.Email.Trim(), req.Password, ct);
                if (result.Status == "mfa_required" && result.SessionId is { } sid)
                {
                    pending.Add(sid, user.UserId());
                    return Results.Ok(new { status = "mfa_required", sessionId = sid });
                }
                return await SaveConnection(result, user.UserId(), db, protector, http, ct);
            }
            catch (GarminLoginException e) { return Results.Json(new { error = e.Message }, statusCode: e.Status); }
        }).RequireRateLimiting("garmin-login");

        g.MapPost("/garmin/mfa", async (MfaRequest req, ClaimsPrincipal user, IGarminAuthClient auth, PendingMfa pending,
            AppDbContext db, ISecretProtector protector, IHttpClientFactory http, CancellationToken ct) =>
        {
            if (Common.Validate(req) is { } invalid) return invalid;
            if (!pending.Owns(req.SessionId, user.UserId()))
                return Results.Json(new { error = "The verification has expired. Start the process again." }, statusCode: 410);
            try
            {
                var result = await auth.VerifyMfaAsync(req.SessionId, req.Code, ct);
                pending.Remove(req.SessionId);
                return await SaveConnection(result, user.UserId(), db, protector, http, ct);
            }
            catch (GarminLoginException e)
            {
                if (e.Status != 401) pending.Remove(req.SessionId); // wrong code can be retried; anything else cannot
                return Results.Json(new { error = e.Message }, statusCode: e.Status);
            }
        }).RequireRateLimiting("garmin-login");

        g.MapDelete("/garmin", async (bool? deleteData, ClaimsPrincipal user, AppDbContext db) =>
        {
            var id = user.UserId();
            await db.GarminConnections.Where(c => c.UserId == id).ExecuteDeleteAsync();
            if (deleteData == true)
            {
                await db.Activities.Where(a => a.UserId == id).ExecuteDeleteAsync(); // details cascade
                await db.SleepEntries.Where(a => a.UserId == id).ExecuteDeleteAsync();
                await db.WeightEntries.Where(a => a.UserId == id).ExecuteDeleteAsync();
                await db.GearItems.Where(a => a.UserId == id).ExecuteDeleteAsync();
                await db.UserRecords.Where(a => a.UserId == id).ExecuteDeleteAsync();
            }
            return Results.NoContent();
        });

        g.MapPost("/garmin/import-settings", async (ClaimsPrincipal user, IGarminApiFactory factory, AppDbContext db, CancellationToken ct) =>
        {
            var api = await factory.OpenAsync(user.UserId(), ct);
            if (api is null) return Results.Json(new { error = "Connect your Garmin account first." }, statusCode: 400);
            var warnings = new List<string>();
            try
            {
                var (pace, lthr) = await SyncService.FetchThresholdsAsync(api, ct);
                var profile = await api.GetJsonAsync("userprofile-service/userprofile/user-settings", null, ct);
                double? maxHr = new[] { Num(profile?["maxHeartRate"]), Num(profile?["heartRate"]?["maxHeartRate"]), Num(profile?["biometricProfile"]?["maxHeartRate"]) }
                    .FirstOrDefault(v => v > 0);
                if (maxHr is null)
                {
                    var maxes = await db.Activities.AsNoTracking().Where(a => a.UserId == user.UserId()).OrderByDescending(a => a.StartTime).Take(100).Select(a => a.Summary).ToListAsync(ct);
                    var hrs = maxes.Select(s => Num(JsonNode.Parse(s)!["maxHR"])).Where(v => v > 0).ToList();
                    if (hrs.Count > 0) { maxHr = hrs.Max(); warnings.Add($"Max HR derived from history ({hrs.Count} activities)"); }
                }
                var result = new JsonObject();
                if (pace is not null) result["thresholdPace"] = pace;
                if (maxHr > 100) { result["maxHR"] = (int)maxHr!.Value; result["lthrRunning"] = lthr ?? (int)Math.Round(maxHr.Value * 0.89); }
                else { warnings.Add("Could not determine max HR"); if (lthr is not null) result["lthrRunning"] = lthr; }
                if (warnings.Count > 0) result["warnings"] = new JsonArray(warnings.Select(w => (JsonNode)JsonValue.Create(w)!).ToArray());
                return Results.Content(result.ToJsonString(), "application/json");
            }
            catch (GarminApiException e) { return Results.Json(new { error = e.Message }, statusCode: 502); }
        }).RequireRateLimiting("sync");

        // ---- Sync ------------------------------------------------------------------------------------------------------
        g.MapPost("/sync", async (ClaimsPrincipal user, ISyncQueue queue) =>
            await queue.TryEnqueueAsync(new SyncRequest(user.UserId(), SyncScope.All))
                ? Results.Accepted(value: new { status = "started" })
                : Results.Json(new { error = "A sync is already running or no Garmin account is connected." }, statusCode: 409))
            .RequireRateLimiting("sync");

        g.MapGet("/sync/status", async (ClaimsPrincipal user, AppDbContext db) =>
        {
            var c = await db.GarminConnections.AsNoTracking().FirstOrDefaultAsync(x => x.UserId == user.UserId());
            return Results.Ok(new { syncing = c?.SyncRunning ?? false, dataRevision = c?.DataRevision ?? 0, lastSyncAt = c?.LastSyncAt, lastError = c?.LastSyncError, status = c?.Status ?? "disconnected",
                progress = c is { SyncRunning: true, SyncPhase: not null } ? new { phase = c.SyncPhase, done = c.SyncDone, total = c.SyncTotal } : null });
        });

        g.MapPost("/activities/{id:long}/refresh", async (long id, ClaimsPrincipal user, AppDbContext db, ISyncQueue queue) =>
        {
            var uid = user.UserId();
            if (!await db.Activities.AnyAsync(a => a.UserId == uid && a.Id == id)) return Results.NotFound();
            return await queue.TryEnqueueAsync(new SyncRequest(uid, SyncScope.Activities, id))
                ? Results.Accepted(value: new { status = "started" })
                : Results.Json(new { error = "A sync is already running or no Garmin account is connected." }, statusCode: 409);
        }).RequireRateLimiting("sync");

        // ---- Data (always scoped to the authenticated user) -----------------------------------------------------------
        g.MapGet("/activities", async (ClaimsPrincipal user, AppDbContext db) =>
        {
            var uid = user.UserId();
            var rows = await db.Activities.AsNoTracking().Where(a => a.UserId == uid).OrderByDescending(a => a.StartTime).Select(a => a.Summary).ToListAsync();
            return Results.Content("[" + string.Join(",", rows) + "]", "application/json");
        });

        g.MapGet("/workouts/today", async (DateOnly date, ClaimsPrincipal user, IGarminApiFactory factory, CancellationToken ct) =>
        {
            var api = await factory.OpenAsync(user.UserId(), ct);
            if (api is null) return Results.Ok(Array.Empty<object>());
            try
            {
                var day = date.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
                var response = await api.GetJsonAsync("workout-service/schedule/workoutScheduleByPeriod",
                    new Dictionary<string, string> { ["startDate"] = day, ["endDate"] = day }, ct);
                if (response is null) return Results.Ok(Array.Empty<object>());
                var workouts = GetWorkoutRows(response);
                if (workouts is null) return Results.Json(new { error = "Garmin returned an unexpected workout schedule." }, statusCode: 502);

                var result = workouts.OfType<JsonObject>().Select(workout => new
                {
                    workoutId = Num(workout["workoutId"]) is { } id ? (long?)id : null,
                    scheduledWorkoutId = Num(workout["scheduledWorkoutId"]) is { } scheduledId ? (long?)scheduledId : null,
                    name = Str(workout["workoutName"]) ?? Str(workout["name"]) ?? Str(workout["title"]) ?? "",
                    sport = Str(workout["workoutType"]) ?? Str(workout["sportTypeKey"]),
                    durationSeconds = Num(workout["estimatedDurationInSecs"]) ?? Num(workout["durationInSeconds"]) ?? Num(workout["duration"]),
                }).Where(workout => !string.IsNullOrWhiteSpace(workout.name)).ToArray();
                return Results.Ok(result);
            }
            catch (GarminApiException e) { return Results.Json(new { error = e.Message }, statusCode: 502); }
        });

        g.MapGet("/activities/{id:long}", async (long id, ClaimsPrincipal user, AppDbContext db) =>
        {
            var uid = user.UserId();
            var d = await db.ActivityDetails.AsNoTracking().Where(x => x.UserId == uid && x.ActivityId == id).Select(x => x.Data).FirstOrDefaultAsync();
            if (d is not null) return Results.Content(d, "application/json");
            var s = await db.Activities.AsNoTracking().Where(x => x.UserId == uid && x.Id == id).Select(x => x.Summary).FirstOrDefaultAsync();
            return s is null ? Results.NotFound() : Results.Content(s, "application/json"); // summary-only until details sync
        });

        g.MapGet("/stats", async (ClaimsPrincipal user, AppDbContext db) =>
        {
            var uid = user.UserId();
            var rows = await db.Activities.AsNoTracking().Where(a => a.UserId == uid).Select(a => new { a.Sport, a.Summary }).ToListAsync();
            var vo2 = rows.Select(r => (date: Str(JsonNode.Parse(r.Summary)!["startTime"])?[..10], v: Num(JsonNode.Parse(r.Summary)!["vo2max"])))
                .Where(x => x.v > 0 && x.date is not null).OrderBy(x => x.date).Select(x => new { date = x.date, value = x.v }).ToList();
            var rec = await db.UserRecords.AsNoTracking().Where(r => r.UserId == uid).Select(r => new { r.CurrentVo2Max }).FirstOrDefaultAsync();
            return Results.Ok(new
            {
                totalActivities = rows.Count,
                byType = rows.GroupBy(r => r.Sport).ToDictionary(x => x.Key, x => x.Count()),
                vo2maxHistory = vo2,
                currentVo2max = rec?.CurrentVo2Max,
                syncedAt = (await db.GarminConnections.AsNoTracking().Where(c => c.UserId == uid).Select(c => c.LastSyncAt).FirstOrDefaultAsync()) ?? DateTime.UtcNow,
            });
        });

        g.MapGet("/records", async (ClaimsPrincipal user, AppDbContext db) =>
        {
            var uid = user.UserId();
            var d = await db.UserRecords.AsNoTracking().Where(r => r.UserId == uid).Select(r => r.Data).FirstOrDefaultAsync();
            return Results.Content(d ?? """{"bestEfforts":[],"cyclingBestEfforts":[],"racePredictions":{}}""", "application/json");
        });

        g.MapGet("/sleep", async (ClaimsPrincipal user, AppDbContext db) =>
        {
            var uid = user.UserId();
            var rows = await db.SleepEntries.AsNoTracking().Where(s => s.UserId == uid).OrderBy(s => s.Date).Select(s => s.Data).ToListAsync();
            return Results.Content("[" + string.Join(",", rows) + "]", "application/json");
        });

        g.MapGet("/weight", async (ClaimsPrincipal user, AppDbContext db) =>
        {
            var uid = user.UserId();
            var rows = await db.WeightEntries.AsNoTracking().Where(s => s.UserId == uid).OrderBy(s => s.Date).Select(s => s.Data).ToListAsync();
            return Results.Content("[" + string.Join(",", rows) + "]", "application/json");
        });

        g.MapGet("/gear", async (ClaimsPrincipal user, AppDbContext db) =>
        {
            var uid = user.UserId();
            var rows = (await db.GearItems.AsNoTracking().Where(s => s.UserId == uid).Select(s => s.Data).ToListAsync()).Select(d => JsonNode.Parse(d)!).ToList();
            var sorted = rows.OrderBy(r => Str(r["status"]) != "active").ThenBy(r => Str(r["type"]), StringComparer.Ordinal).ThenBy(r => Str(r["name"]), StringComparer.Ordinal);
            return Results.Content("[" + string.Join(",", sorted.Select(r => r.ToJsonString())) + "]", "application/json");
        });

        // ---- External refresh token (least privilege: can only trigger "fetch new activities" for its owner) -------------
        var tok = app.MapGroup("/api/settings/sync-token").RequireAuthorization();
        tok.MapGet("", async (ClaimsPrincipal user, AppDbContext db) =>
        {
            var t = await db.SyncTokens.AsNoTracking().FirstOrDefaultAsync(x => x.UserId == user.UserId());
            return Results.Ok(new { exists = t is not null, createdAt = t?.CreatedAt, lastUsedAt = t?.LastUsedAt });
        });
        tok.MapPost("", async (ClaimsPrincipal user, AppDbContext db) =>
        {
            var id = user.UserId();
            var token = "gs_" + Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)).TrimEnd('=').Replace('+', '-').Replace('/', '_');
            var hash = Hash(token);
            var t = await db.SyncTokens.FirstOrDefaultAsync(x => x.UserId == id);
            if (t is null) db.SyncTokens.Add(new SyncToken { UserId = id, TokenHash = hash });
            else { t.TokenHash = hash; t.CreatedAt = DateTime.UtcNow; t.LastUsedAt = null; }
            await db.SaveChangesAsync();
            return Results.Ok(new { token }); // shown once; only the hash is stored
        });
        tok.MapDelete("", async (ClaimsPrincipal user, AppDbContext db) =>
        {
            var id = user.UserId();
            await db.SyncTokens.Where(x => x.UserId == id).ExecuteDeleteAsync();
            return Results.NoContent();
        });

        app.MapPost("/api/external/sync", async (HttpRequest request, AppDbContext db, ISyncQueue queue) =>
        {
            var header = request.Headers.Authorization.ToString();
            if (!header.StartsWith("Bearer gs_", StringComparison.Ordinal)) return Results.Json(new { error = "Unauthorized." }, statusCode: 401);
            var hash = Hash(header["Bearer ".Length..]);
            var t = await db.SyncTokens.FirstOrDefaultAsync(x => x.TokenHash == hash);
            if (t is null) return Results.Json(new { error = "Unauthorized." }, statusCode: 401);
            t.LastUsedAt = DateTime.UtcNow;
            await db.SaveChangesAsync();
            return await queue.TryEnqueueAsync(new SyncRequest(t.UserId, SyncScope.Activities))
                ? Results.Accepted(value: new { status = "started" })
                : Results.Json(new { error = "A sync is already running or no Garmin account is connected." }, statusCode: 409);
        }).AllowAnonymous().RequireRateLimiting("external");
    }

    private static string Hash(string token) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token))).ToLowerInvariant();
    private static double? Num(JsonNode? n) => GarminNormalizer.Num(n);
    private static string? Str(JsonNode? n) => GarminNormalizer.Str(n);

    private static JsonArray? GetWorkoutRows(JsonNode? response)
    {
        if (response is JsonArray rows) return rows;
        if (response is not JsonObject obj) return null;
        foreach (var key in new[] { "workouts", "scheduledWorkouts", "workoutSchedule", "workoutScheduleSummaries" })
            if (obj[key] is JsonArray values) return values;
        return null;
    }

    private static async Task<IResult> SaveConnection(LoginResult result, Guid userId, AppDbContext db, ISecretProtector protector,
        IHttpClientFactory http, CancellationToken ct)
    {
        var tokens = result.Tokens is null ? null : GarminTokens.Parse(result.Tokens);
        if (tokens is null) return Results.Json(new { error = "Garmin did not return a valid session." }, statusCode: 502);
        string? name = null;
        try { name = await new GarminApi(http.CreateClient(GarminApiFactory.ClientName), tokens, _ => Task.CompletedTask).GetDisplayNameAsync(ct); }
        catch (GarminApiException) { /* cosmetic only */ }

        var enc = protector.Protect(tokens.Serialize(), userId.ToString());
        var c = await db.GarminConnections.FirstOrDefaultAsync(x => x.UserId == userId, ct);
        if (c is null) db.GarminConnections.Add(new GarminConnection { UserId = userId, EncryptedTokens = enc, GarminDisplayName = name });
        else { c.EncryptedTokens = enc; c.GarminDisplayName = name ?? c.GarminDisplayName; c.Status = "connected"; c.LastSyncError = null; c.ConnectedAt = DateTime.UtcNow; }
        await db.SaveChangesAsync(ct);
        return Results.Ok(new { status = "connected", displayName = name });
    }
}
