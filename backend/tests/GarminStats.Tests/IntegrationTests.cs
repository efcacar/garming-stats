using Microsoft.AspNetCore.Hosting;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using GarminStats.Api.Data;
using GarminStats.Api.Garmin;
using GarminStats.Api.Security;
using GarminStats.Api.Sync;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace GarminStats.Tests;

public sealed class AppFixture : WebApplicationFactory<Program>, IAsyncLifetime
{
    public readonly FakeGarminHandler Garmin = new();
    public readonly FakeAuthClient Auth = new();
    private readonly string _db = "garminstats_test_" + Guid.NewGuid().ToString("N")[..8];
    /// <summary>TEST_PG (server connection string without Database) or, by default, the developer's user-secrets connection string.</summary>
    private static string PgServer
    {
        get
        {
            if (Environment.GetEnvironmentVariable("TEST_PG") is { Length: > 0 } env) return env;
            var id = (System.Reflection.CustomAttributeExtensions.GetCustomAttribute<Microsoft.Extensions.Configuration.UserSecrets.UserSecretsIdAttribute>(typeof(Program).Assembly))?.UserSecretsId;
            var file = id is null ? null : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".microsoft", "usersecrets", id, "secrets.json");
            var cs = file is not null && File.Exists(file) ? System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(file))?["ConnectionStrings:Default"]?.GetValue<string>() : null;
            if (cs is null) throw new InvalidOperationException("Set TEST_PG or the user-secret ConnectionStrings:Default (see README).");
            var b = new Npgsql.NpgsqlConnectionStringBuilder(cs); b.Remove("Database");
            return b.ConnectionString;
        }
    }
    // Throwaway secrets, different on every run: nothing sensitive lives in the repository.
    private static readonly string TestKey = Convert.ToBase64String(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32));
    private static readonly string TestSharedSecret = Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(24));

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");
        builder.UseSetting("Security:AuthRateLimitPerMinute", "1000");
        builder.UseSetting("Sync:DelayScale", "0");
        builder.UseSetting("Security:RefreshReuseGraceSeconds", "0");
        builder.UseSetting("ConnectionStrings:Default", $"{PgServer};Database={_db}");
        builder.UseSetting("Security:ActiveKeyId", "test");
        builder.UseSetting("Security:EncryptionKeys:test", TestKey);
        builder.UseSetting("GarminAuth:Secret", TestSharedSecret);
        builder.ConfigureTestServices(s =>
        {
            s.RemoveAll<IGarminApiFactory>(); s.AddSingleton<IGarminApiFactory>(new FakeApiFactory(Garmin));
            s.RemoveAll<IGarminAuthClient>(); s.AddSingleton<IGarminAuthClient>(Auth);
        });
    }

    public HttpClient NewClient()
    {
        var c = CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = true, AllowAutoRedirect = false });
        c.DefaultRequestHeaders.Add("X-Requested-With", "XMLHttpRequest");
        return c;
    }

    /// <summary>The first call creates the admin (bootstrap); every later user registers with a real invitation, like in production.</summary>
    public async Task<HttpClient> NewUserAsync(string email)
    {
        var c = NewClient();
        string? invite = null;
        using (var scope = Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            if (await db.Users.AnyAsync())
            {
                var admin = await db.Users.FirstAsync(u => u.IsAdmin);
                invite = Tokens.NewSecret("gi_");
                db.Invitations.Add(new Invitation { TokenHash = Tokens.Hash(invite), Email = email, CreatedByUserId = admin.Id, ExpiresAt = DateTime.UtcNow.AddDays(1) });
                await db.SaveChangesAsync();
            }
        }
        var r = await c.PostAsJsonAsync("/api/auth/register", new { email, password = "correct horse battery", inviteToken = invite });
        r.EnsureSuccessStatusCode();
        return c;
    }

    public async Task<JsonNode> WaitSyncAsync(HttpClient c)
    {
        for (var i = 0; i < 100; i++)
        {
            var s = (await c.GetFromJsonAsync<JsonNode>("/api/sync/status"))!;
            if (!s["syncing"]!.GetValue<bool>()) return s;
            await Task.Delay(100);
        }
        throw new TimeoutException("sync did not finish");
    }

    public Task InitializeAsync() => Task.CompletedTask;
    async Task IAsyncLifetime.DisposeAsync()
    {
        try { using var scope = Services.CreateScope(); await scope.ServiceProvider.GetRequiredService<AppDbContext>().Database.EnsureDeletedAsync(); } catch { }
        await base.DisposeAsync();
    }
}

public class IntegrationTests : IAsyncLifetime
{
    // A fresh app + database per test keeps them independent (the fake Garmin state is per-instance too).
    private readonly AppFixture f = new();
    public Task InitializeAsync() => Task.CompletedTask;
    public async Task DisposeAsync() => await ((IAsyncLifetime)f).DisposeAsync();

    private static async Task<JsonNode> J(HttpResponseMessage r) => (await r.Content.ReadFromJsonAsync<JsonNode>())!;

    [Fact]
    public async Task TodayWorkouts_ReturnsScheduledWorkoutSummariesFromGarmin()
    {
        var a = await f.NewUserAsync("workouts@example.com");
        Assert.True((await a.PostAsJsonAsync("/api/garmin/connect", new { email = "garmin@example.com", password = "pw-garmin" })).IsSuccessStatusCode);
        f.Garmin.ScheduledWorkoutsJson = """{"data":{"workoutScheduleSummariesScalar":[{"workoutId":123,"scheduledWorkoutId":456,"workoutName":"Easy run","workoutType":"RUNNING","estimatedDurationInSecs":1800,"scheduleDate":"2026-12-24"}]}}""";

        var workouts = (await a.GetFromJsonAsync<JsonArray>("/api/workouts/today?date=2026-12-24"))!;

        Assert.Single(workouts);
        Assert.Equal("Easy run", workouts[0]!["name"]!.GetValue<string>());
        Assert.Equal(1800, workouts[0]!["durationSeconds"]!.GetValue<double>());
        Assert.Contains("/graphql-gateway/graphql", f.Garmin.Requests);
    }

    [Fact]
    public async Task FullFlow_ConnectSync_StoresPerUserAndEncrypted()
    {
        var a = await f.NewUserAsync("a@example.com");
        Assert.Equal(HttpStatusCode.Conflict, (await a.PostAsync("/api/sync", null)).StatusCode); // not connected yet

        var connect = await a.PostAsJsonAsync("/api/garmin/connect", new { email = "garmin@example.com", password = "pw-garmin" });
        Assert.True(connect.IsSuccessStatusCode, $"{(int)connect.StatusCode} {await connect.Content.ReadAsStringAsync()}");
        Assert.Equal("connected", (await J(connect))["status"]!.GetValue<string>());
        Assert.Equal("pw-garmin", f.Auth.LastPassword);

        // The Garmin password is never stored; tokens are encrypted at rest.
        using (var scope = f.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var enc = await db.GarminConnections.Select(c => c.EncryptedTokens).FirstAsync();
            Assert.StartsWith("v1.", enc);
            Assert.DoesNotContain("super-secret-refresh", enc);
            Assert.DoesNotContain("di_token", enc);
        }

        Assert.Equal(HttpStatusCode.Accepted, (await a.PostAsync("/api/sync", null)).StatusCode);
        var status = await f.WaitSyncAsync(a);
        Assert.Null(status["progress"]); // progress only exists while a sync is running
        using (var pscope = f.Services.CreateScope())
        {
            var conn = await pscope.ServiceProvider.GetRequiredService<AppDbContext>().GarminConnections.AsNoTracking().FirstAsync();
            Assert.Null(conn.SyncPhase); Assert.Equal(0, conn.SyncDone);
        }
        Assert.Null(status["lastError"]?.GetValue<string>());

        var list = (await a.GetFromJsonAsync<JsonArray>("/api/activities"))!;
        Assert.Equal(2, list.Count);
        Assert.Equal(1002, list[0]!["id"]!.GetValue<long>()); // newest first
        Assert.Equal(10, list[0]!["distance"]!.GetValue<double>());
        Assert.Equal(300, list[0]!["avgPace"]!.GetValue<double>());

        var detail = (await a.GetFromJsonAsync<JsonNode>("/api/activities/1001"))!;
        Assert.Equal(2, detail["samples"]!.AsArray().Count);
        Assert.Equal(300, detail["laps"]![0]!["avgPace"]!.GetValue<double>() is var p && p > 0 ? 300 : 0);
        Assert.Equal("ACTIVE", detail["laps"]![0]!["intensityType"]!.GetValue<string>());
        Assert.Equal(1, detail["hrZones"]!.AsArray().Count);
        Assert.Equal(3, detail["gpxCoords"]![0]!.AsArray().Count); // lat, lon, ele
        Assert.Equal(18.5, detail["avgTemperature"]!.GetValue<double>());
        Assert.Equal(1, detail["workoutBlocks"]!.AsArray().Count);

        var stats = (await a.GetFromJsonAsync<JsonNode>("/api/stats"))!;
        Assert.Equal(2, stats["totalActivities"]!.GetValue<int>());
    }

    [Fact]
    public async Task Sync_RepairsStoredActivities_ThatLookIncomplete()
    {
        var a = await f.NewUserAsync("inc@example.com");
        Assert.True((await a.PostAsJsonAsync("/api/garmin/connect", new { email = "g@example.com", password = "pw-garmin" })).IsSuccessStatusCode);
        Assert.True((await a.PostAsync("/api/sync", null)).IsSuccessStatusCode);
        await f.WaitSyncAsync(a);

        // Simulate an activity saved while Garmin was still processing it: empty summary and unfinished details.
        long id;
        using (var scope = f.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var act = await db.Activities.FirstAsync();
            id = act.Id;
            var o = System.Text.Json.Nodes.JsonNode.Parse(act.Summary)!.AsObject(); o["duration"] = 0; act.Summary = o.ToJsonString();
            (await db.ActivityDetails.FirstAsync(d => d.ActivityId == id)).Complete = false;
            await db.SaveChangesAsync();
        }

        Assert.True((await a.PostAsync("/api/sync", null)).IsSuccessStatusCode);
        await f.WaitSyncAsync(a);

        using var scope2 = f.Services.CreateScope();
        var db2 = scope2.ServiceProvider.GetRequiredService<AppDbContext>();
        var fixedAct = await db2.Activities.FirstAsync(x => x.Id == id);
        Assert.Equal(3000, System.Text.Json.Nodes.JsonNode.Parse(fixedAct.Summary)!["duration"]!.GetValue<double>());
        Assert.True((await db2.ActivityDetails.FirstAsync(d => d.ActivityId == id)).Complete);
    }

    [Fact]
    public async Task SyncStatus_ReportsProgress_XofY_WhileDownloadingDetails()
    {
        f.Garmin.ActivityIds.Clear();
        f.Garmin.ActivityIds.AddRange([2001, 2002, 2003, 2004, 2005]);
        f.Garmin.DetailDelayMs = 150;
        var a = await f.NewUserAsync("p@example.com");
        Assert.True((await a.PostAsJsonAsync("/api/garmin/connect", new { email = "g@example.com", password = "pw-garmin" })).IsSuccessStatusCode);
        Assert.True((await a.PostAsync("/api/sync", null)).IsSuccessStatusCode);

        var seen = new List<(int done, int total)>();
        for (var i = 0; i < 200; i++)
        {
            var s = (await a.GetFromJsonAsync<JsonNode>("/api/sync/status"))!;
            if (s["progress"] is { } p && p["phase"]!.GetValue<string>() == "details") seen.Add((p["done"]!.GetValue<int>(), p["total"]!.GetValue<int>()));
            if (!s["syncing"]!.GetValue<bool>()) break;
            await Task.Delay(40);
        }
        Assert.NotEmpty(seen);
        Assert.All(seen, x => Assert.Equal(5, x.total));
        Assert.True(seen.Select(x => x.done).Distinct().Count() >= 3, "progress should advance while running");
        Assert.Equal(seen.Select(x => x.done).OrderBy(x => x), seen.Select(x => x.done)); // never goes backwards
        Assert.All(seen, x => Assert.InRange(x.done, 0, 5));
    }

    [Fact]
    public async Task Users_CannotSeeOrRefreshEachOthersData()
    {
        var a = await f.NewUserAsync("iso-a@example.com");
        await a.PostAsJsonAsync("/api/garmin/connect", new { email = "x@example.com", password = "pw" });
        await a.PostAsync("/api/sync", null);
        await f.WaitSyncAsync(a);
        Assert.NotEmpty((await a.GetFromJsonAsync<JsonArray>("/api/activities"))!);

        var b = await f.NewUserAsync("iso-b@example.com");
        Assert.Empty((await b.GetFromJsonAsync<JsonArray>("/api/activities"))!);
        Assert.Equal(HttpStatusCode.NotFound, (await b.GetAsync("/api/activities/1001")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await b.PostAsync("/api/activities/1001/refresh", null)).StatusCode);
        Assert.Equal(0, (await b.GetFromJsonAsync<JsonNode>("/api/stats"))!["totalActivities"]!.GetValue<int>());

        var anon = f.NewClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await anon.GetAsync("/api/activities")).StatusCode);
    }

    [Fact]
    public async Task ExternalRefresh_FetchesOnlyNewActivities_WithPerUserToken()
    {
        var a = await f.NewUserAsync("ext@example.com");
        await a.PostAsJsonAsync("/api/garmin/connect", new { email = "x@example.com", password = "pw" });
        await a.PostAsync("/api/sync", null);
        await f.WaitSyncAsync(a);

        var token = (await J(await a.PostAsync("/api/settings/sync-token", null)))["token"]!.GetValue<string>();
        Assert.StartsWith("gs_", token);
        using (var scope = f.Services.CreateScope())
            _ = (await scope.ServiceProvider.GetRequiredService<AppDbContext>().SyncTokens.Select(t => t.TokenHash).FirstAsync());

        f.Garmin.ActivityIds.Add(1003);
        lock (f.Garmin.Requests) f.Garmin.Requests.Clear();

        var ext = f.CreateClient(); // no cookies, no CSRF header: token only
        var bad = new HttpRequestMessage(HttpMethod.Post, "/api/external/sync"); bad.Headers.Add("Authorization", "Bearer gs_nope");
        Assert.Equal(HttpStatusCode.Unauthorized, (await ext.SendAsync(bad)).StatusCode);
        var good = new HttpRequestMessage(HttpMethod.Post, "/api/external/sync"); good.Headers.Add("Authorization", $"Bearer {token}");
        Assert.Equal(HttpStatusCode.Accepted, (await ext.SendAsync(good)).StatusCode);
        await f.WaitSyncAsync(a);

        Assert.Equal(3, (await a.GetFromJsonAsync<JsonArray>("/api/activities"))!.Count);
        string[] reqs; lock (f.Garmin.Requests) reqs = f.Garmin.Requests.ToArray();
        Assert.Contains(reqs, r => r.Contains("/activity/1003/details"));
        Assert.DoesNotContain(reqs, r => r.Contains("/activity/1001/") || r.Contains("/activity/1002/")); // existing ones untouched
    }

    [Fact]
    public async Task IndividualRefresh_ReloadsOneActivity()
    {
        var a = await f.NewUserAsync("one@example.com");
        await a.PostAsJsonAsync("/api/garmin/connect", new { email = "x@example.com", password = "pw" });
        await a.PostAsync("/api/sync", null);
        await f.WaitSyncAsync(a);
        lock (f.Garmin.Requests) f.Garmin.Requests.Clear();

        Assert.Equal(HttpStatusCode.Accepted, (await a.PostAsync("/api/activities/1002/refresh", null)).StatusCode);
        await f.WaitSyncAsync(a);
        string[] reqs; lock (f.Garmin.Requests) reqs = f.Garmin.Requests.ToArray();
        Assert.Contains(reqs, r => r.Contains("/activity/1002/details"));
        Assert.DoesNotContain(reqs, r => r.Contains("/activity/1001/"));
    }

    [Fact]
    public async Task Mfa_FlowIsBoundToTheUserThatStartedIt()
    {
        f.Auth.RequireMfa = true;
        try
        {
            var a = await f.NewUserAsync("mfa-a@example.com");
            var start = await J(await a.PostAsJsonAsync("/api/garmin/connect", new { email = "x@example.com", password = "pw" }));
            Assert.Equal("mfa_required", start["status"]!.GetValue<string>());
            var sid = start["sessionId"]!.GetValue<string>();

            var b = await f.NewUserAsync("mfa-b@example.com");
            Assert.Equal(HttpStatusCode.Gone, (await b.PostAsJsonAsync("/api/garmin/mfa", new { sessionId = sid, code = "123456" })).StatusCode);

            Assert.Equal(HttpStatusCode.Unauthorized, (await a.PostAsJsonAsync("/api/garmin/mfa", new { sessionId = sid, code = "000000" })).StatusCode);
            var ok = await a.PostAsJsonAsync("/api/garmin/mfa", new { sessionId = sid, code = "123456" });
            Assert.Equal("connected", (await J(ok))["status"]!.GetValue<string>());
        }
        finally { f.Auth.RequireMfa = false; }
    }

    [Fact]
    public async Task SessionKeyRing_IsStoredInTheDatabase_Encrypted()
    {
        var a = await f.NewUserAsync("keys@example.com");
        Assert.Equal(HttpStatusCode.OK, (await a.GetAsync("/api/auth/me")).StatusCode); // the cookie round-trips through the DB-backed key ring
        using var scope = f.Services.CreateScope();
        var keys = await scope.ServiceProvider.GetRequiredService<AppDbContext>().DataProtectionKeys.ToListAsync();
        Assert.NotEmpty(keys);
        Assert.All(keys, k =>
        {
            Assert.DoesNotContain("masterKey", k.Xml);   // the raw key material must not be readable from a DB dump
            Assert.Contains("v1.", k.Xml);                // wrapped by SecretProtector
        });
    }

    [Fact]
    public async Task Csrf_And_Validation()
    {
        var a = await f.NewUserAsync("sec@example.com");
        var noHeader = f.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = false });
        Assert.Equal(HttpStatusCode.Forbidden, (await noHeader.PostAsJsonAsync("/api/auth/login", new { email = "sec@example.com", password = "correct horse battery" })).StatusCode);

        Assert.Equal(HttpStatusCode.Unauthorized, (await f.NewClient().PostAsJsonAsync("/api/auth/login", new { email = "sec@example.com", password = "bad bad bad bad" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await a.PostAsJsonAsync("/api/garmin/connect", new { email = "not-an-email", password = "x" })).StatusCode);
        var wrong = await a.PostAsJsonAsync("/api/garmin/connect", new { email = "x@example.com", password = "wrong" });
        Assert.Equal(HttpStatusCode.Unauthorized, wrong.StatusCode);
    }
}
