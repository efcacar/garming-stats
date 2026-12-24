using System.Net;
using System.Text;
using GarminStats.Api.Garmin;
using GarminStats.Api.Sync;

namespace GarminStats.Tests;

/// <summary>Canned Garmin Connect responses. Records every request path so tests can assert what was (not) fetched.</summary>
public sealed class FakeGarminHandler : HttpMessageHandler
{
    public readonly List<string> Requests = new();
    public List<long> ActivityIds { get; } = [1001, 1002];
    public string ScheduledWorkoutsJson { get; set; } = """{"data":{"workoutScheduleSummariesScalar":[]}}""";
    /// <summary>Slows the per-activity detail download so tests can observe sync progress mid-run.</summary>
    public int DetailDelayMs { get; set; }

    private static string Act(long id) => $$"""
        {"activityId":{{id}},"activityName":"Carrera {{id}}","activityType":{"typeKey":"running"},"startTimeLocal":"2026-11-{{(id % 28 + 1):00}} 08:00:00",
         "distance":10000.0,"duration":3000.0,"averageSpeed":3.3333,"averageHR":150.0,"maxHR":175.0,"calories":700.0,"elevationGain":50.0,"vO2MaxValue":52.0}
        """;

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        var pathAndQuery = request.RequestUri!.PathAndQuery;
        lock (Requests) Requests.Add(pathAndQuery);
        var path = request.RequestUri.AbsolutePath;
        string? json = null;
        if (path.EndsWith("/activitylist-service/activities/search/activities"))
            json = "[" + string.Join(",", ActivityIds.OrderByDescending(i => i).Select(Act)) + "]";
        else if (path.EndsWith("/details"))
        {
            if (DetailDelayMs > 0) await Task.Delay(DetailDelayMs, ct);
            json = """{"metricDescriptors":[{"key":"sumElapsedDuration","metricsIndex":0},{"key":"directHeartRate","metricsIndex":1},{"key":"sumDistance","metricsIndex":2}],"activityDetailMetrics":[{"metrics":[0,140,0]},{"metrics":[10,150,35]}]}""";
        }
        else if (path.EndsWith("/splits"))
            json = """{"lapDTOs":[{"lapIndex":1,"distance":1000,"duration":300,"averageSpeed":3.33,"averageHR":150,"elevationGain":5,"elevationLoss":3,"intensityType":"ACTIVE"}]}""";
        else if (path.EndsWith("/hrTimeInZones"))
            json = """[{"zoneNumber":1,"secsInZone":600,"zoneLowBoundary":100,"zoneName":"Zone 1"}]""";
        else if (path.EndsWith("/typedsplits"))
            json = """{"splits":[{"lapIndexes":[1],"type":"INTERVAL_ACTIVE","distance":1000,"duration":300,"averageSpeed":3.33,"messageIndex":1}]}""";
        else if (path.Contains("/download-service/export/gpx/"))
            json = """<?xml version="1.0"?><gpx xmlns="http://www.topografix.com/GPX/1/1"><trk><trkseg><trkpt lat="39.47" lon="-0.37"><ele>12.4</ele></trkpt><trkpt lat="39.48" lon="-0.38"><ele>13.4</ele></trkpt></trkseg></trk></gpx>""";
        else if (path.EndsWith("/gear-service/gear/filterGear"))
            json = "[]";
        else if (path.EndsWith("/graphql-gateway/graphql"))
            json = ScheduledWorkoutsJson;
        else if (path.Contains("/activity-service/activity/"))
            json = """{"summaryDTO":{"averageTemperature":18.5}}""";
        else if (path.EndsWith("/userprofile-service/socialProfile"))
            json = """{"displayName":"fake-user"}""";

        var resp = json is null
            ? new HttpResponseMessage(HttpStatusCode.NotFound)
            : new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
        return resp;
    }
}

public sealed class FakeApiFactory(FakeGarminHandler handler) : IGarminApiFactory
{
    public Task<GarminApi?> OpenAsync(Guid userId, CancellationToken ct) =>
        Task.FromResult<GarminApi?>(new GarminApi(new HttpClient(handler), new GarminTokens { DiToken = "a.b.c", DiRefreshToken = "r", DiClientId = "c" }, _ => Task.CompletedTask));
}

public sealed class FakeAuthClient : IGarminAuthClient
{
    public bool RequireMfa { get; set; }
    public string? LastPassword { get; private set; }
    private const string Tokens = """{"di_token":"a.b.c","di_refresh_token":"super-secret-refresh","di_client_id":"client"}""";

    public Task<LoginResult> LoginAsync(string email, string password, CancellationToken ct)
    {
        LastPassword = password;
        if (password == "wrong") throw new GarminLoginException("Credenciales de Garmin incorrectas.", 401);
        return Task.FromResult(RequireMfa ? new LoginResult("mfa_required", null, "mfa-session-0123456789") : new LoginResult("ok", Tokens, null));
    }

    public Task<LoginResult> VerifyMfaAsync(string sessionId, string code, CancellationToken ct) =>
        code == "000000" ? throw new GarminLoginException("Incorrect verification code.", 401) : Task.FromResult(new LoginResult("ok", Tokens, null));
}
