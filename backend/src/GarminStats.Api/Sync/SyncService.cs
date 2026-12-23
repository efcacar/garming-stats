using System.Text.Json;
using System.Globalization;
using System.Text.Json.Nodes;
using GarminStats.Api.Data;
using GarminStats.Api.Garmin;
using Microsoft.EntityFrameworkCore;
using static GarminStats.Api.Garmin.GarminNormalizer;

namespace GarminStats.Api.Sync;

public enum SyncScope { Activities, All }
public sealed record SyncRequest(Guid UserId, SyncScope Scope, long? ActivityId = null);

/// <summary>
/// Per-user port of fetch/sync.py. Everything is stored in PostgreSQL scoped by user id; nothing touches the filesystem.
/// </summary>
public sealed class SyncService(AppDbContext db, IGarminApiFactory factory, IConfiguration config, ILogger<SyncService> log)
{
    /// <summary>Politeness delay between Garmin calls (scaled by Sync:DelayScale; 0 disables it, e.g. in tests).</summary>
    private Task Pause(int ms, CancellationToken ct) =>
        config.GetValue("Sync:DelayScale", 1.0) is var k and > 0 ? Task.Delay((int)(ms * k), ct) : Task.CompletedTask;

    private static readonly TimeSpan StaleLock = TimeSpan.FromMinutes(30);
    private static readonly HashSet<string> NonGpsSports = ["strength", "padel"];

    /// <summary>Atomically claims the per-user sync slot (safe across multiple API instances).</summary>
    public async Task<bool> TryBeginAsync(Guid userId)
    {
        var stale = DateTime.UtcNow - StaleLock;
        var n = await db.GarminConnections
            .Where(c => c.UserId == userId && c.Status == "connected" && (!c.SyncRunning || c.SyncStartedAt < stale) && !db.Users.Any(u => u.Id == userId && u.IsBlocked))
            .ExecuteUpdateAsync(s => s.SetProperty(c => c.SyncRunning, true).SetProperty(c => c.SyncStartedAt, DateTime.UtcNow)
                .SetProperty(c => c.SyncPhase, (string?)null).SetProperty(c => c.SyncDone, 0).SetProperty(c => c.SyncTotal, 0).SetProperty(c => c.LastSyncError, (string?)null));
        return n == 1;
    }

    public async Task RunAsync(SyncRequest req, CancellationToken ct)
    {
        string? error = null;
        var cancelled = false;
        try
        {
            var api = await factory.OpenAsync(req.UserId, ct) ?? throw new GarminAuthExpiredException();
            if (req.ActivityId is { } id) await RefreshOneAsync(api, req.UserId, id, ct);
            else
            {
                await SyncActivitiesAsync(api, req.UserId, ct);
                if (req.Scope == SyncScope.All) await SyncHealthAsync(api, req.UserId, ct);
            }
        }
        catch (GarminAuthExpiredException e)
        {
            error = e.Message;
            await db.GarminConnections.Where(c => c.UserId == req.UserId)
                .ExecuteUpdateAsync(s => s.SetProperty(c => c.Status, "reauth_required"), CancellationToken.None);
        }
        catch (GarminApiException e) { error = e.Message; }
        catch (OperationCanceledException) { cancelled = true; }
        catch (Exception e)
        {
            log.LogError(e, "Sync failed for user {UserId}", req.UserId);
            error = "Unexpected error during sync.";
        }
        finally
        {
            var err = error;
            await ProgressAsync(req.UserId, null, 0, 0);
            var query = db.GarminConnections.Where(c => c.UserId == req.UserId);
            if (cancelled) // interrupted (shutdown): free the slot, keep the previous status and timestamps
                await query.ExecuteUpdateAsync(s => s.SetProperty(c => c.SyncRunning, false).SetProperty(c => c.SyncStartedAt, (DateTime?)null), CancellationToken.None);
            else if (err is null)
                await query.ExecuteUpdateAsync(s => s.SetProperty(c => c.SyncRunning, false).SetProperty(c => c.SyncStartedAt, (DateTime?)null)
                    .SetProperty(c => c.LastSyncAt, DateTime.UtcNow).SetProperty(c => c.LastSyncError, (string?)null), CancellationToken.None);
            else // a failed run keeps the previous successful timestamp
                await query.ExecuteUpdateAsync(s => s.SetProperty(c => c.SyncRunning, false).SetProperty(c => c.SyncStartedAt, (DateTime?)null)
                    .SetProperty(c => c.LastSyncError, err), CancellationToken.None);
            await BumpRevisionAsync(req.UserId);
        }
    }

    /// <summary>Publishes sync progress (polled by the UI). Cheap single-row update.</summary>
    private Task ProgressAsync(Guid userId, string? phase, int done, int total) =>
        db.GarminConnections.Where(c => c.UserId == userId)
            .ExecuteUpdateAsync(s => s.SetProperty(c => c.SyncPhase, phase).SetProperty(c => c.SyncDone, done).SetProperty(c => c.SyncTotal, total), CancellationToken.None);

    private Task BumpRevisionAsync(Guid userId) =>
        db.GarminConnections.Where(c => c.UserId == userId)
            .ExecuteUpdateAsync(s => s.SetProperty(c => c.DataRevision, c => c.DataRevision + 1), CancellationToken.None);

    // ---- Activities ------------------------------------------------------------------------------------------------
    private async Task SyncActivitiesAsync(GarminApi api, Guid userId, CancellationToken ct)
    {
        var known = (await db.Activities.AsNoTracking().Where(a => a.UserId == userId).Select(a => a.Id).ToListAsync(ct)).ToHashSet();
        var firstSync = known.Count == 0;
        var newIds = new List<long>();

        // Stored activities that look incomplete (details missing/partial, or a summary saved while Garmin was still processing it)
        // are re-read from the listing too, so their summary is refreshed and their details are retried.
        var incomplete = await IncompleteActivitiesAsync(userId, ct);
        var forceDetail = incomplete.Where(i => i.SummaryIncomplete).Select(i => i.Id).ToHashSet();
        var stillLooking = incomplete.Select(i => i.Id).ToHashSet();
        var pages = 0;
        await ProgressAsync(userId, "listing", 0, 0);

        // Newest first. After the first sync we stop at the first page without unknown activities.
        for (var start = 0; ; start += 100)
        {
            var page = (await api.GetJsonAsync("activitylist-service/activities/search/activities",
                new Dictionary<string, string> { ["start"] = start.ToString(), ["limit"] = "100" }, ct))?.AsArray();
            if (page is null || page.Count == 0) break;
            var unknownInPage = 0;
            foreach (var raw in page)
            {
                if (raw is null) continue;
                JsonObject summary;
                try { summary = NormalizeSummary(raw); } catch (Exception e) { log.LogWarning("Could not normalize an activity: {Message}", e.Message); continue; }
                if (summary["id"]?.GetValue<double>() is not { } idD || idD <= 0) continue;
                var id = (long)idD;
                if (known.Contains(id))
                {
                    if (stillLooking.Remove(id))
                    {
                        await UpsertSummaryAsync(userId, id, summary, ct); // refresh the stored summary
                        // Only re-download everything if Garmin now has the data; otherwise (e.g. a genuinely empty activity) don't redo it on every sync.
                        if (!(summary["duration"]?.GetValue<double>() > 0)) forceDetail.Remove(id);
                    }
                    continue;
                }
                unknownInPage++;
                await UpsertSummaryAsync(userId, id, summary, ct);
                known.Add(id);
                newIds.Add(id);
            }
            if (newIds.Count > 0) { await BumpRevisionAsync(userId); await ProgressAsync(userId, "listing", newIds.Count, 0); }
            // Keep paging while there are new activities, or incomplete stored ones not found yet (bounded: they may no longer exist in Garmin).
            if (page.Count < 100 || (!firstSync && unknownInPage == 0 && (stillLooking.Count == 0 || ++pages >= MaxIncompletePages))) break;
            await Pause(300, ct);
        }

        // Details for new activities plus any with missing/incomplete details (retried like the original script).
        var pending = await db.Activities.AsNoTracking()
            .Where(a => a.UserId == userId && !db.ActivityDetails.Any(d => d.UserId == userId && d.ActivityId == a.Id && d.Complete))
            .OrderByDescending(a => a.StartTime).Select(a => a.Id).ToListAsync(ct);
        var done = 0;
        await ProgressAsync(userId, "details", 0, pending.Count);
        foreach (var id in pending)
        {
            ct.ThrowIfCancellationRequested();
            try { await SyncDetailAsync(api, userId, id, force: forceDetail.Contains(id), ct); }
            catch (GarminAuthExpiredException) { throw; }
            catch (GarminRateLimitedException) { throw; }
            catch (GarminApiException e) { log.LogWarning("Detail {Id} failed: {Message}", id, e.Message); }
            await BumpRevisionAsync(userId);
            await ProgressAsync(userId, "details", ++done, pending.Count);
            await Pause(500, ct);
        }
    }

    private const int MaxIncompletePages = 10;

    private sealed record IncompleteActivity(long Id, bool SummaryIncomplete);

    /// <summary>Activities whose details never finished downloading, or whose stored summary has no duration (saved before Garmin finished processing).</summary>
    private async Task<List<IncompleteActivity>> IncompleteActivitiesAsync(Guid userId, CancellationToken ct)
    {
        var rows = await db.Activities.AsNoTracking().Where(a => a.UserId == userId)
            .Select(a => new { a.Id, a.Summary, DetailsComplete = db.ActivityDetails.Any(d => d.UserId == userId && d.ActivityId == a.Id && d.Complete) })
            .ToListAsync(ct);
        var result = new List<IncompleteActivity>();
        foreach (var r in rows)
        {
            var summaryBad = false;
            try { summaryBad = !(JsonNode.Parse(r.Summary)?["duration"]?.GetValue<double>() > 0); } catch { summaryBad = true; }
            if (summaryBad || !r.DetailsComplete) result.Add(new IncompleteActivity(r.Id, summaryBad));
        }
        return result;
    }

    private async Task UpsertSummaryAsync(Guid userId, long id, JsonObject summary, CancellationToken ct)
    {
        var start = DateTime.TryParse(Str(summary["startTime"]), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var dt)
            ? DateTime.SpecifyKind(dt, DateTimeKind.Utc) : DateTime.UtcNow;
        var a = await db.Activities.FindAsync([userId, id], ct);
        if (a is null) { a = new Activity { UserId = userId, Id = id }; db.Activities.Add(a); }
        a.StartTime = start; a.Sport = Str(summary["sport"]) ?? "other"; a.Title = Str(summary["title"]) ?? "";
        a.Summary = summary.ToJsonString(); a.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
        db.ChangeTracker.Clear();
    }

    private async Task RefreshOneAsync(GarminApi api, Guid userId, long id, CancellationToken ct)
    {
        if (!await db.Activities.AnyAsync(a => a.UserId == userId && a.Id == id, ct))
            throw new GarminApiException("Activity not found.");
        await SyncDetailAsync(api, userId, id, force: true, ct);
    }

    private async Task<T?> Section<T>(Func<Task<T?>> fetch, Func<T?, bool> valid, string label, Guid userId, long id) where T : class
    {
        try
        {
            var raw = await fetch();
            if (valid(raw)) return raw;
        }
        catch (GarminAuthExpiredException) { throw; }
        catch (GarminRateLimitedException) { throw; }
        catch (GarminApiException e) { log.LogWarning("{Label} unavailable for {Id}: {Message}", label, id, e.Message); }
        return null;
    }

    private async Task SyncDetailAsync(GarminApi api, Guid userId, long id, bool force, CancellationToken ct)
    {
        var activity = await db.Activities.AsNoTracking().FirstAsync(a => a.UserId == userId && a.Id == id, ct);
        var summary = JsonNode.Parse(activity.Summary)!.AsObject();
        var row = await db.ActivityDetails.FirstOrDefaultAsync(d => d.UserId == userId && d.ActivityId == id, ct);
        var cached = row is null ? new JsonObject() : JsonNode.Parse(row.Data)!.AsObject();
        var full = new JsonObject();
        foreach (var kv in cached) full[kv.Key] = kv.Value?.DeepClone();
        foreach (var kv in summary) full[kv.Key] = kv.Value?.DeepClone();

        // Temperature lives in the single-activity summaryDTO, not in the list payload.
        if (force || cached["temperatureSynced"]?.GetValue<bool>() != true)
        {
            var one = await Section(() => api.GetJsonAsync($"activity-service/activity/{id}", null, ct),
                n => n?["summaryDTO"] is JsonObject, "temperature", userId, id);
            if (one is not null)
            {
                full["avgTemperature"] = Val(Num(one["summaryDTO"]?["averageTemperature"]));
                full["temperatureSynced"] = true;
                summary["avgTemperature"] = full["avgTemperature"]?.DeepClone();
                activity = await db.Activities.FirstAsync(a => a.UserId == userId && a.Id == id, ct);
                activity.Summary = summary.ToJsonString();
                activity.UpdatedAt = DateTime.UtcNow;
            }
            await Pause(300, ct);
        }
        else summary["avgTemperature"] = cached["avgTemperature"]?.DeepClone();

        var complete = true;
        async Task Run(string field, Func<Task<JsonNode?>> fetch, Func<JsonNode?, bool> valid, Func<JsonNode, JsonNode> normalize, Func<bool>? skip = null)
        {
            if (!force && (skip?.Invoke() ?? SectionDone(cached, field))) return;
            var raw = await Section(fetch, valid, field, userId, id);
            if (raw is not null) { full[field] = normalize(raw); full[field + "Synced"] = true; }
            else { full[field + "Synced"] = false; complete = false; }
            await Pause(300, ct);
        }

        var q = new Dictionary<string, string> { ["maxChartSize"] = "2000", ["maxPolylineSize"] = "4000" };
        await Run("samples", () => api.GetJsonAsync($"activity-service/activity/{id}/details", q, ct),
            n => n?["activityDetailMetrics"] is JsonArray, NormalizeSamples);
        await Run("laps", () => api.GetJsonAsync($"activity-service/activity/{id}/splits", null, ct),
            n => n is JsonObject o && (o["lapDTOs"] is JsonArray || o["splits"] is JsonArray),
            n => NormalizeLaps((n["lapDTOs"] ?? n["splits"])?.AsArray()),
            skip: () => SectionDone(cached, "laps") && !(cached["laps"] as JsonArray ?? []).Any(l => l is JsonObject lo && (!lo.ContainsKey("intensityType") || !lo.ContainsKey("elevationLoss"))));
        await Run("hrZones", () => api.GetJsonAsync($"activity-service/activity/{id}/hrTimeInZones", null, ct),
            n => n is JsonArray, n => NormalizeHrZones(n.AsArray()));
        await Run("gear", () => api.GetJsonAsync("gear-service/gear/filterGear", new Dictionary<string, string> { ["activityId"] = id.ToString() }, ct),
            n => n is JsonArray a && a.All(i => i is JsonObject o && !string.IsNullOrEmpty(Str(o["uuid"]))), n => NormalizeGear(n.AsArray()));
        await Run("workoutBlocks", () => api.GetJsonAsync($"activity-service/activity/{id}/typedsplits", null, ct),
            n => n?["splits"] is JsonArray, NormalizeWorkoutBlocks);
        // Planned targets (pace / power / HR per step) come from the workout the activity was started from, if any.
        await Run("workoutTargets", async () =>
            {
                var workoutId = await FindWorkoutIdAsync(api, summary, id, ct);
                if (workoutId is not > 0) { log.LogInformation("Activity {Id} has no linked workout; no targets to sync.", id); return new JsonObject(); }
                return await api.GetJsonAsync($"workout-service/workout/{(long)workoutId.Value}", null, ct);
            },
            n => n is JsonObject, n => NormalizeWorkoutTargets(n));

        var sport = activity.Sport;
        var coords = cached["gpxCoords"] as JsonArray;
        var needsGpx = coords is null || coords.Count == 0 || !coords.Any(c => c is JsonArray ca && ca.Count >= 3);
        if (!NonGpsSports.Contains(sport) && (force || needsGpx))
        {
            var gpx = await Section(() => api.GetTextAsync($"download-service/export/gpx/activity/{id}", ct), g => !string.IsNullOrWhiteSpace(g), "gpx", userId, id);
            var pts = gpx is null ? new JsonArray() : ParseGpx(gpx);
            if (pts.Count > 0) full["gpxCoords"] = pts;
            await Pause(300, ct);
        }
        full["gpxCoords"] ??= new JsonArray();

        // Legacy fields expected by the UI.
        full["samples"] ??= new JsonArray(); full["laps"] ??= new JsonArray(); full["hrZones"] ??= new JsonArray();

        if (row is null) { row = new ActivityDetail { UserId = userId, ActivityId = id }; db.ActivityDetails.Add(row); }
        row.Data = full.ToJsonString(); row.Complete = complete; row.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
        db.ChangeTracker.Clear();
    }

    /// <summary>The workout id is in the activity listing; older stored summaries lack it, so look it up there (newest pages first).</summary>
    private static async Task<double?> FindWorkoutIdAsync(GarminApi api, JsonObject summary, long id, CancellationToken ct)
    {
        if (Num(summary["workoutId"]) is > 0 and var known) return known;
        var one = await api.GetJsonAsync($"activity-service/activity/{id}", null, ct);
        var fromOne = Num(one?["workoutId"]) ?? Num(one?["metadataDTO"]?["workoutId"]);
        if (fromOne is > 0) return fromOne;
        for (var start = 0; start < 500; start += 100)
        {
            var page = (await api.GetJsonAsync("activitylist-service/activities/search/activities",
                new Dictionary<string, string> { ["start"] = start.ToString(), ["limit"] = "100" }, ct))?.AsArray();
            if (page is null || page.Count == 0) break;
            var hit = page.FirstOrDefault(a => Num(a?["activityId"]) == id);
            if (hit is not null) return Num(hit["workoutId"]);
        }
        return null;
    }

    private static bool SectionDone(JsonObject cached, string field)
    {
        var legacy = field is "samples" or "laps" or "hrZones" ? cached[field] is JsonArray { Count: > 0 } : cached.ContainsKey(field);
        return cached[field + "Synced"]?.GetValue<bool>() ?? legacy;
    }

    // ---- Health data, gear, records, thresholds -----------------------------------------------------------------------------
    private async Task SyncHealthAsync(GarminApi api, Guid userId, CancellationToken ct)
    {
        var steps = new (string Name, Func<Task> Run)[]
        {
            ("records", () => SyncRecordsAsync(api, userId, ct)),
            ("sleep", () => SyncSleepAsync(api, userId, ct)),
            ("gear", () => SyncGearAsync(api, userId, ct)),
            ("weight", () => SyncWeightAsync(api, userId, ct)),
            ("thresholds", () => SyncThresholdsAsync(api, userId, ct)),
        };
        await ProgressAsync(userId, "health", 0, steps.Length);
        for (var i = 0; i < steps.Length; i++)
        {
            await Step(steps[i].Name, steps[i].Run);
            await ProgressAsync(userId, "health", i + 1, steps.Length);
        }
    }

    private async Task Step(string name, Func<Task> action)
    {
        try { await action(); }
        catch (GarminAuthExpiredException) { throw; }
        catch (GarminRateLimitedException) { throw; }
        catch (Exception e) when (e is GarminApiException or HttpRequestException or JsonException or FormatException)
        {
            log.LogWarning("{Step} sync skipped: {Message}", name, e.Message);
        }
    }

    private async Task SyncRecordsAsync(GarminApi api, Guid userId, CancellationToken ct)
    {
        var name = await api.GetDisplayNameAsync(ct);
        var race = await api.GetJsonAsync($"metrics-service/metrics/racepredictions/latest/{name}", null, ct) ?? new JsonObject();
        var prs = await api.GetJsonAsync($"personalrecord-service/personalrecord/prs/{name}", null, ct) as JsonArray;
        var (running, cycling) = ParsePersonalRecords(prs);
        if (running.Count == 0) running = await ComputeRunningBestEffortsAsync(userId, ct);
        if (cycling.Count == 0) cycling = await ComputeCyclingBestEffortsAsync(userId, ct);

        var records = new JsonObject { ["racePredictions"] = race.DeepClone(), ["bestEfforts"] = running, ["cyclingBestEfforts"] = cycling };
        var vo2 = await FetchCurrentVo2Async(api, userId, ct);
        var row = await db.UserRecords.FirstOrDefaultAsync(r => r.UserId == userId, ct);
        if (row is null) { row = new UserRecords { UserId = userId }; db.UserRecords.Add(row); }
        row.Data = records.ToJsonString(); row.CurrentVo2Max = vo2 ?? row.CurrentVo2Max; row.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
        db.ChangeTracker.Clear();
    }

    private static (JsonArray running, JsonArray cycling) ParsePersonalRecords(JsonArray? raw)
    {
        var runMap = new Dictionary<int, (double km, string label)> { [1] = (1, "1 km"), [3] = (5, "5 km"), [4] = (10, "10 km"), [5] = (21.097, "Half marathon"), [6] = (42.195, "Marathon") };
        var cycMap = new Dictionary<int, (string label, string kind)> { [8] = ("Longest ride", "distance"), [9] = ("Biggest climb", "elevation"), [11] = ("40 km", "time") };
        var running = new List<(double km, JsonObject o)>(); var cycling = new List<(int type, JsonObject o)>();
        foreach (var pr in raw ?? [])
        {
            if (pr is null) continue;
            var typeId = (int?)Num(pr["typeId"]); var value = Num(pr["value"]); var actId = Num(pr["activityId"]);
            if (typeId is null || value is null or 0 || actId is null or 0) continue;
            var dateNode = pr["activityStartDateTimeLocal"] ?? pr["prStartTimeLocal"];
            var date = Num(dateNode) is { } ms && dateNode is JsonValue v && !v.TryGetValue<string>(out _)
                ? DateTimeOffset.FromUnixTimeMilliseconds((long)ms).ToString("yyyy-MM-dd") : (Str(dateNode) ?? "")[..Math.Min(10, (Str(dateNode) ?? "").Length)];
            var title = Str(pr["activityName"]) ?? "";
            if (runMap.TryGetValue(typeId.Value, out var r))
                running.Add((r.km, new JsonObject { ["km"] = r.km, ["label"] = r.label, ["activityId"] = (long)actId.Value, ["date"] = date,
                    ["duration"] = (long)value.Value, ["pace"] = Math.Round(value.Value / r.km), ["title"] = title }));
            else if (cycMap.TryGetValue(typeId.Value, out var c))
                cycling.Add((typeId.Value, new JsonObject { ["typeId"] = typeId, ["label"] = c.label, ["kind"] = c.kind, ["activityId"] = (long)actId.Value,
                    ["date"] = date, ["value"] = Math.Round(value.Value, 1), ["title"] = title }));
        }
        return (new JsonArray(running.OrderBy(x => x.km).Select(x => (JsonNode)x.o).ToArray()),
                new JsonArray(cycling.OrderBy(x => x.type).Select(x => (JsonNode)x.o).ToArray()));
    }

    private async Task<JsonArray> ComputeRunningBestEffortsAsync(Guid userId, CancellationToken ct)
    {
        (int km, string label)[] targets = [(1, "1 km"), (5, "5 km"), (10, "10 km"), (21, "Half marathon")];
        var bests = new Dictionary<int, JsonObject>();
        var rows = db.ActivityDetails.AsNoTracking().Where(d => d.UserId == userId && db.Activities.Any(a => a.UserId == userId && a.Id == d.ActivityId && a.Sport == "running"))
            .Select(d => d.Data).AsAsyncEnumerable();
        await foreach (var data in rows.WithCancellation(ct))
        {
            var d = JsonNode.Parse(data)!;
            var kmLaps = (d["laps"] as JsonArray ?? []).Where(l => Math.Abs((Num(l?["distance"]) ?? 0) - 1) < 0.1 && (Num(l?["duration"]) ?? 0) > 0).Select(l => Num(l!["duration"])!.Value).ToList();
            if (kmLaps.Count == 0) continue;
            foreach (var (km, label) in targets)
            {
                if (kmLaps.Count < km) continue;
                for (var i = 0; i + km <= kmLaps.Count; i++)
                {
                    var t = kmLaps.Skip(i).Take(km).Sum();
                    if (bests.TryGetValue(km, out var prev) && t >= Num(prev["duration"])!.Value) continue;
                    bests[km] = new JsonObject { ["km"] = km, ["label"] = label, ["activityId"] = Num(d["id"]), ["date"] = (Str(d["startTime"]) ?? "")[..10],
                        ["duration"] = t, ["pace"] = Math.Round(t / km), ["title"] = Str(d["title"]) ?? "" };
                }
            }
        }
        return new JsonArray(bests.OrderBy(b => b.Key).Select(b => (JsonNode)b.Value).ToArray());
    }

    private async Task<JsonArray> ComputeCyclingBestEffortsAsync(Guid userId, CancellationToken ct)
    {
        (int km, string label, double tol)[] targets = [(30, "30 km", 1.5), (40, "40 km", 2.0), (50, "50 km", 2.5), (100, "100 km", 5.0)];
        string[] recovery = ["activación", "activacion", "recupera", "easy", "regenera", "suave", "rodaje suave"];
        var bests = new Dictionary<int, JsonObject>();
        var sums = await db.Activities.AsNoTracking().Where(a => a.UserId == userId && a.Sport == "cycling").Select(a => a.Summary).ToListAsync(ct);
        foreach (var s in sums)
        {
            var d = JsonNode.Parse(s)!;
            var title = (Str(d["title"]) ?? "").ToLowerInvariant();
            if (recovery.Any(title.Contains)) continue;
            var dist = Num(d["distance"]) ?? 0; var dur = Num(d["duration"]) ?? 0;
            if (dist == 0 || dur == 0) continue;
            var speed = dist / (dur / 3600);
            if (speed < 15) continue;
            foreach (var (km, label, tol) in targets)
            {
                if (Math.Abs(dist - km) > tol) continue;
                if (bests.TryGetValue(km, out var prev) && speed <= Num(prev["speed"])!.Value) continue;
                bests[km] = new JsonObject { ["km"] = km, ["label"] = label, ["activityId"] = Num(d["id"]), ["date"] = (Str(d["startTime"]) ?? "")[..10],
                    ["duration"] = dur, ["distance"] = Math.Round(dist, 2), ["speed"] = Math.Round(speed, 2), ["title"] = Str(d["title"]) ?? "" };
            }
        }
        return new JsonArray(bests.OrderBy(b => b.Key).Select(b => (JsonNode)b.Value).ToArray());
    }

    private static double? ExtractVo2(JsonNode? n)
    {
        if (n is not JsonObject d) return null;
        static double? InRange(JsonNode? x) => Num(x) is { } f && f > 20 && f < 100 ? Math.Round(f, 1) : null;
        var mrv = d["mostRecentVO2Max"];
        if (mrv is JsonObject) { if (ExtractVo2(mrv) is { } v) return v; }
        else if (InRange(mrv) is { } v2) return v2;
        foreach (var key in new[] { "vo2MaxPreciseValue", "vo2MaxValue", "vO2MaxValue", "vo2Max", "currentVo2Max", "generic" })
        {
            var x = d[key];
            if (x is null) continue;
            if (x is JsonObject) { if (ExtractVo2(x) is { } nested) return nested; }
            else if (InRange(x) is { } f) return f;
        }
        return null;
    }

    private async Task<double?> FetchCurrentVo2Async(GarminApi api, Guid userId, CancellationToken ct)
    {
        var today = DateTime.Now.ToString("yyyy-MM-dd");
        var name = await api.GetDisplayNameAsync(ct);
        var sources = new (string path, Dictionary<string, string>? q)[]
        {
            ($"metrics-service/metrics/trainingstatus/aggregated/{today}", null),
            ($"metrics-service/metrics/maxmet/daily/{today}/{today}", null),
            ($"usersummary-service/usersummary/daily/{name}", new() { ["calendarDate"] = today }),
        };
        foreach (var (path, q) in sources)
        {
            try
            {
                var res = await api.GetJsonAsync(path, q, ct);
                if (res is JsonArray arr) res = arr.FirstOrDefault();
                var v = ExtractVo2(res);
                if (v is null && res is JsonObject o) foreach (var sub in o.Select(kv => kv.Value)) if ((v = ExtractVo2(sub)) is not null) break;
                if (v is not null) return v;
            }
            catch (GarminApiException e) when (e is not GarminAuthExpiredException and not GarminRateLimitedException) { log.LogDebug("VO2 source failed: {Message}", e.Message); }
        }
        var recent = await db.Activities.AsNoTracking().Where(a => a.UserId == userId).OrderByDescending(a => a.StartTime).Take(30).Select(a => a.Summary).ToListAsync(ct);
        var best = recent.Select(s => Num(JsonNode.Parse(s)!["vo2max"])).Where(v => v > 20).OrderByDescending(v => v).FirstOrDefault();
        return best is null ? null : Math.Round(best.Value, 1);
    }

    private const int SleepOverlapDays = 2, WeightOverlapDays = 7;

    private async Task SyncSleepAsync(GarminApi api, Guid userId, CancellationToken ct, int initialDays = 90)
    {
        var name = await api.GetDisplayNameAsync(ct);
        var today = DateOnly.FromDateTime(DateTime.Now);
        var last = await db.SleepEntries.Where(s => s.UserId == userId).MaxAsync(s => (DateOnly?)s.Date, ct);
        // Re-read the last days too: Garmin completes/corrects recent sleep after the fact.
        var start = last is { } l ? l.AddDays(-SleepOverlapDays) : today.AddDays(-(initialDays - 1));
        for (var day = start; day <= today; day = day.AddDays(1))
        {
            var raw = await api.GetJsonAsync($"wellness-service/wellness/dailySleepData/{name}",
                new Dictionary<string, string> { ["date"] = day.ToString("yyyy-MM-dd"), ["nonSleepBufferMinutes"] = "60" }, ct);
            var dto = raw?["dailySleepDTO"];
            if (dto is not null && (Num(dto["sleepTimeSeconds"]) ?? 0) > 0)
            {
                var entry = new JsonObject
                {
                    ["date"] = day.ToString("yyyy-MM-dd"),
                    ["durationSeconds"] = Num(dto["sleepTimeSeconds"]), ["deepSeconds"] = Num(dto["deepSleepSeconds"]) ?? 0,
                    ["lightSeconds"] = Num(dto["lightSleepSeconds"]) ?? 0, ["remSeconds"] = Num(dto["remSleepSeconds"]) ?? 0,
                    ["awakeSeconds"] = Num(dto["awakeSleepSeconds"]) ?? 0,
                    ["score"] = Val(Num(dto["sleepScores"]?["overall"]?["value"]) ?? Num(dto["sleepScore"])),
                    ["startGMT"] = Val(Num(dto["sleepStartTimestampGMT"])), ["endGMT"] = Val(Num(dto["sleepEndTimestampGMT"])),
                    ["avgHRV"] = Val(Num(dto["averageHrvValue"])), ["avgSpO2"] = Val(Num(dto["averageSpO2Value"])), ["restingHR"] = Val(Num(dto["restingHeartRate"])),
                };
                await UpsertSeriesAsync(db.SleepEntries, userId, day, entry, ct);
            }
            await Pause(200, ct);
        }
    }

    private async Task UpsertSeriesAsync<T>(DbSet<T> set, Guid userId, DateOnly date, JsonObject entry, CancellationToken ct) where T : class
    {
        var existing = await set.FindAsync([userId, date], ct);
        if (existing is SleepEntry s) s.Data = entry.ToJsonString();
        else if (existing is WeightEntry w) w.Data = entry.ToJsonString();
        else if (typeof(T) == typeof(SleepEntry)) set.Add((T)(object)new SleepEntry { UserId = userId, Date = date, Data = entry.ToJsonString() });
        else set.Add((T)(object)new WeightEntry { UserId = userId, Date = date, Data = entry.ToJsonString() });
        await db.SaveChangesAsync(ct);
        db.ChangeTracker.Clear();
    }

    private async Task SyncGearAsync(GarminApi api, Guid userId, CancellationToken ct)
    {
        var profile = await api.GetJsonAsync("userprofile-service/userprofile/user-settings", null, ct);
        var pk = Num(profile?["id"]) ?? Num(profile?["userProfileId"]);
        if (pk is null) return;
        var list = await api.GetJsonAsync("gear-service/gear/filterGear", new Dictionary<string, string> { ["userProfilePk"] = ((long)pk.Value).ToString() }, ct) as JsonArray;
        var items = new List<JsonObject>();
        foreach (var g in list ?? [])
        {
            if (g is null || string.IsNullOrEmpty(Str(g["customMakeModel"]) is { Length: > 0 } cm ? cm : Str(g["displayName"]))) continue;
            var item = NormalizeGearItem(g);
            if (Str(g["uuid"]) is { Length: > 0 } uuid)
            {
                try
                {
                    var stats = await api.GetJsonAsync($"gear-service/gear/stats/{uuid}", null, ct);
                    item["totalDistance"] = Val(Num(stats?["totalDistance"])); item["totalActivities"] = Val(Num(stats?["totalActivities"]));
                    await Pause(150, ct);
                }
                catch (GarminApiException e) when (e is not GarminAuthExpiredException and not GarminRateLimitedException) { }
            }
            items.Add(item);
        }
        if (items.Count == 0) return;
        var seen = items.Select(i => Str(i["uuid"])!).Where(u => u.Length > 0).ToHashSet();
        await db.GearItems.Where(x => x.UserId == userId && !seen.Contains(x.Uuid)).ExecuteDeleteAsync(ct);
        foreach (var item in items.Where(i => !string.IsNullOrEmpty(Str(i["uuid"]))))
        {
            var uuid = Str(item["uuid"])!;
            var row = await db.GearItems.FindAsync([userId, uuid], ct);
            if (row is null) db.GearItems.Add(new GearItem { UserId = userId, Uuid = uuid, Data = item.ToJsonString() }); else row.Data = item.ToJsonString();
        }
        await db.SaveChangesAsync(ct);
        db.ChangeTracker.Clear();
    }

    private async Task SyncWeightAsync(GarminApi api, Guid userId, CancellationToken ct, int initialDays = 365)
    {
        var today = DateOnly.FromDateTime(DateTime.Now);
        var last = await db.WeightEntries.Where(w => w.UserId == userId).MaxAsync(w => (DateOnly?)w.Date, ct);
        // Re-read the last week: weigh-ins can be added or edited afterwards (e.g. synced from a scale later).
        var start = last is { } l ? l.AddDays(-WeightOverlapDays) : today.AddDays(-(initialDays - 1));
        if (last is null)
        {
            var first = WeightParser.Extract(await api.GetJsonAsync("weight-service/weight/first", null, ct));
            if (first.Count > 0 && DateOnly.Parse(Str(first[0]["date"])!) is var fd && fd < start) start = fd;
        }
        if (start > today) return;
        var s = start.ToString("yyyy-MM-dd"); var e = today.ToString("yyyy-MM-dd");
        var payloads = new List<JsonNode?>();
        foreach (var (path, q) in new (string, Dictionary<string, string>?)[]
        {
            ("weight-service/weight/daterangesnapshot", new() { ["startDate"] = s, ["endDate"] = e }),
            ($"weight-service/weight/range/{s}/{e}", new() { ["includeAll"] = "true" }),
            ("weight-service/weight/dateRange", new() { ["startDate"] = s, ["endDate"] = e }),
        })
        {
            try { payloads.Add(await api.GetJsonAsync(path, q, ct)); await Pause(200, ct); }
            catch (GarminApiException ex) when (ex is not GarminAuthExpiredException and not GarminRateLimitedException) { log.LogDebug("weight source failed: {Message}", ex.Message); }
        }
        var merged = new Dictionary<string, JsonObject>();
        foreach (var p in payloads) WeightParser.Merge(merged, WeightParser.Extract(p));
        foreach (var (date, entry) in merged)
        {
            var d = DateOnly.Parse(date);
            var existing = await db.WeightEntries.FindAsync([userId, d], ct);
            if (existing is not null) { var prev = JsonNode.Parse(existing.Data)!.AsObject(); var m = new Dictionary<string, JsonObject> { [date] = prev }; WeightParser.Merge(m, [entry]); entry.Clear(); foreach (var kv in m[date]) entry[kv.Key] = kv.Value?.DeepClone(); }
            await UpsertSeriesAsync(db.WeightEntries, userId, d, entry, ct);
        }
    }

    private async Task SyncThresholdsAsync(GarminApi api, Guid userId, CancellationToken ct)
    {
        var (pace, lthr) = await FetchThresholdsAsync(api, ct);
        if (pace is null && lthr is null) return;
        var s = await db.UserSettings.FirstOrDefaultAsync(x => x.UserId == userId, ct);
        if (s is null) { s = new UserSettings { UserId = userId }; db.UserSettings.Add(s); }
        if (pace is { } p) s.ThresholdPace = p;
        if (lthr is { } h) s.LthrRunning = h;
        s.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
        db.ChangeTracker.Clear();
    }

    /// <summary>Latest running lactate threshold (pace sec/km, HR) with the same sanity ranges as the original script.</summary>
    public static async Task<(int? pace, int? lthr)> FetchThresholdsAsync(GarminApi api, CancellationToken ct)
    {
        var raw = await api.GetJsonAsync("biometric-service/biometric/latestLactateThreshold", null, ct);
        double? speed = null, hr = null;
        foreach (var entry in raw is JsonArray arr ? arr : raw is JsonObject ? [raw] : [])
        {
            speed ??= Num(entry?["speed"]);
            hr ??= Num(entry?["heartRate"]) ?? Num(entry?["hearRate"]);
        }
        int? pace = null, lthr = null;
        if (speed is > 0) { var p = (int)Math.Round(1000 / speed.Value); if (p is >= 180 and <= 480) pace = p; }
        if (hr is { } h) { var v = (int)Math.Round(h); if (v is >= 100 and <= 220) lthr = v; }
        return (pace, lthr);
    }
}
