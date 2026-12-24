using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace GarminStats.Api.Garmin;

/// <summary>Serialized exactly like garminconnect's Client.dumps(), so tokens from the login service are used as-is.</summary>
public sealed class GarminTokens
{
    [JsonPropertyName("di_token")] public string? DiToken { get; set; }
    [JsonPropertyName("di_refresh_token")] public string? DiRefreshToken { get; set; }
    [JsonPropertyName("di_client_id")] public string? DiClientId { get; set; }

    public static GarminTokens? Parse(string json)
    {
        try { var t = JsonSerializer.Deserialize<GarminTokens>(json); return t?.DiToken is { Length: > 0 } && t.DiRefreshToken is { Length: > 0 } && t.DiClientId is { Length: > 0 } ? t : null; }
        catch (JsonException) { return null; }
    }

    public string Serialize() => JsonSerializer.Serialize(this);

    /// <summary>True when the access token expires within 15 minutes (same rule as the reference client).</summary>
    public bool ExpiresSoon()
    {
        try
        {
            var parts = DiToken!.Split('.');
            var payload = parts[1].Replace('-', '+').Replace('_', '/');
            payload = payload.PadRight(payload.Length + (4 - payload.Length % 4) % 4, '=');
            var exp = JsonNode.Parse(Convert.FromBase64String(payload))?["exp"]?.GetValue<double>();
            return exp is null || DateTimeOffset.UtcNow.ToUnixTimeSeconds() > exp - 900;
        }
        catch { return false; }
    }
}

public class GarminApiException(string message, HttpStatusCode? status = null) : Exception(message)
{
    public HttpStatusCode? Status { get; } = status;
}
public sealed class GarminRateLimitedException() : GarminApiException("Garmin is rate-limiting requests. Try again later.", HttpStatusCode.TooManyRequests);
public sealed class GarminAuthExpiredException() : GarminApiException("The Garmin session has expired. Reconnect your account in My account.", HttpStatusCode.Unauthorized);

/// <summary>
/// Authenticated client for connectapi.garmin.com. Only talks to hard-coded Garmin hosts and never follows redirects,
/// so the Bearer token cannot leak to another domain.
/// </summary>
public sealed class GarminApi(HttpClient http, GarminTokens tokens, Func<GarminTokens, Task> persistTokens)
{
    public const string ApiBase = "https://connectapi.garmin.com/";
    private const string TokenUrl = "https://diauth.garmin.com/di-oauth2-service/oauth/token";
    private const string UserAgent = "GCM-Android-5.23";
    private const string XGarminUserAgent = "com.garmin.android.apps.connectmobile/5.23; ; Google/sdk_gphone64_arm64/google; Android/33; Dalvik/2.1.0";
    private readonly SemaphoreSlim _refreshLock = new(1, 1);
    private string? _displayName;

    public GarminTokens Tokens => tokens;

    private static void ApplyNativeHeaders(HttpRequestMessage r)
    {
        r.Headers.UserAgent.ParseAdd(UserAgent);
        r.Headers.TryAddWithoutValidation("X-Garmin-User-Agent", XGarminUserAgent);
        r.Headers.TryAddWithoutValidation("X-Garmin-Paired-App-Version", "10861");
        r.Headers.TryAddWithoutValidation("X-Garmin-Client-Platform", "Android");
        r.Headers.TryAddWithoutValidation("X-App-Ver", "10861");
        r.Headers.TryAddWithoutValidation("X-Lang", "en");
        r.Headers.TryAddWithoutValidation("X-GCExperience", "GC5");
        r.Headers.AcceptLanguage.ParseAdd("en-US,en;q=0.9");
    }

    public async Task RefreshAsync(CancellationToken ct)
    {
        await _refreshLock.WaitAsync(ct);
        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Post, TokenUrl);
            ApplyNativeHeaders(req);
            req.Headers.Authorization = new AuthenticationHeaderValue("Basic",
                Convert.ToBase64String(Encoding.UTF8.GetBytes($"{tokens.DiClientId}:")));
            req.Headers.Accept.ParseAdd("application/json");
            req.Content = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["grant_type"] = "refresh_token",
                ["client_id"] = tokens.DiClientId!,
                ["refresh_token"] = tokens.DiRefreshToken!,
            });
            using var resp = await http.SendAsync(req, ct);
            if (resp.StatusCode == HttpStatusCode.TooManyRequests) throw new GarminRateLimitedException();
            if (resp.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
                throw new GarminAuthExpiredException();
            if (!resp.IsSuccessStatusCode) throw new GarminApiException($"Could not refresh the Garmin session ({(int)resp.StatusCode}).", resp.StatusCode);
            var data = JsonNode.Parse(await resp.Content.ReadAsStringAsync(ct));
            tokens.DiToken = data?["access_token"]?.GetValue<string>() ?? throw new GarminApiException("Invalid token refresh response.");
            tokens.DiRefreshToken = data["refresh_token"]?.GetValue<string>() ?? tokens.DiRefreshToken;
            await persistTokens(tokens);
        }
        finally { _refreshLock.Release(); }
    }

    private Task<HttpResponseMessage> SendAsync(string path, IReadOnlyDictionary<string, string>? query, CancellationToken ct) =>
        SendAsync(HttpMethod.Get, path, query, null, ct);

    private async Task<HttpResponseMessage> SendAsync(HttpMethod method, string path, IReadOnlyDictionary<string, string>? query,
        Func<HttpContent?>? contentFactory, CancellationToken ct)
    {
        if (path.Contains("..") || path.Contains('?') || path.Contains('#') || path.Contains('\\') || path.Contains("//"))
            throw new ArgumentException("Invalid API path.", nameof(path));
        var url = ApiBase + path.TrimStart('/');
        if (query is { Count: > 0 })
            url += "?" + string.Join("&", query.Select(kv => $"{Uri.EscapeDataString(kv.Key)}={Uri.EscapeDataString(kv.Value)}"));

        if (tokens.ExpiresSoon()) await RefreshAsync(ct);

        for (var attempt = 0; ; attempt++)
        {
            var refreshed = false;
            try
            {
                using var req = new HttpRequestMessage(method, url) { Content = contentFactory?.Invoke() };
                ApplyNativeHeaders(req);
                req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", tokens.DiToken);
                var resp = await http.SendAsync(req, HttpCompletionOption.ResponseContentRead, ct);
                if (resp.StatusCode == HttpStatusCode.Unauthorized && !refreshed)
                {
                    resp.Dispose();
                    await RefreshAsync(ct);
                    refreshed = true;
                    using var retry = new HttpRequestMessage(method, url) { Content = contentFactory?.Invoke() };
                    ApplyNativeHeaders(retry);
                    retry.Headers.Authorization = new AuthenticationHeaderValue("Bearer", tokens.DiToken);
                    resp = await http.SendAsync(retry, ct);
                }
                if (resp.StatusCode == HttpStatusCode.TooManyRequests) { resp.Dispose(); throw new GarminRateLimitedException(); }
                if ((int)resp.StatusCode >= 500 && attempt < 2)
                {
                    resp.Dispose();
                    await Task.Delay(TimeSpan.FromSeconds(1 << attempt), ct);
                    continue;
                }
                return resp;
            }
            catch (HttpRequestException) when (attempt < 2) { await Task.Delay(TimeSpan.FromSeconds(1 << attempt), ct); }
            catch (TaskCanceledException) when (!ct.IsCancellationRequested && attempt < 2) { await Task.Delay(TimeSpan.FromSeconds(1 << attempt), ct); }
        }
    }

    /// <summary>POST returning parsed JSON. Empty (204/404) → null. Failures throw <see cref="GarminApiException"/>.</summary>
    public async Task<JsonNode?> PostJsonAsync(string path, JsonNode body, CancellationToken ct = default)
    {
        using var resp = await SendAsync(HttpMethod.Post, path, null,
            () => new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json"), ct);
        if (resp.StatusCode is HttpStatusCode.NoContent or HttpStatusCode.NotFound) return null;
        if (resp.StatusCode == HttpStatusCode.Unauthorized) throw new GarminAuthExpiredException();
        if (!resp.IsSuccessStatusCode) throw new GarminApiException($"Garmin responded {(int)resp.StatusCode}.", resp.StatusCode);
        var bodyText = await resp.Content.ReadAsStringAsync(ct);
        return string.IsNullOrWhiteSpace(bodyText) ? null : JsonNode.Parse(bodyText);
    }

    /// <summary>GET returning parsed JSON. Empty (204/404) → null. Failures throw <see cref="GarminApiException"/>.</summary>
    public async Task<JsonNode?> GetJsonAsync(string path, IReadOnlyDictionary<string, string>? query = null, CancellationToken ct = default)
    {
        using var resp = await SendAsync(path, query, ct);
        if (resp.StatusCode is HttpStatusCode.NoContent or HttpStatusCode.NotFound) return null;
        if (resp.StatusCode == HttpStatusCode.Unauthorized) throw new GarminAuthExpiredException();
        if (!resp.IsSuccessStatusCode) throw new GarminApiException($"Garmin responded {(int)resp.StatusCode}.", resp.StatusCode);
        var body = await resp.Content.ReadAsStringAsync(ct);
        return string.IsNullOrWhiteSpace(body) ? null : JsonNode.Parse(body);
    }

    public async Task<string?> GetTextAsync(string path, CancellationToken ct = default)
    {
        using var resp = await SendAsync(path, null, ct);
        if (resp.StatusCode is HttpStatusCode.NoContent or HttpStatusCode.NotFound) return null;
        if (!resp.IsSuccessStatusCode) throw new GarminApiException($"Garmin responded {(int)resp.StatusCode}.", resp.StatusCode);
        return await resp.Content.ReadAsStringAsync(ct);
    }

    public async Task<byte[]?> GetBytesAsync(string path, CancellationToken ct = default)
    {
        using var resp = await SendAsync(path, null, ct);
        if (resp.StatusCode is HttpStatusCode.NoContent or HttpStatusCode.NotFound) return null;
        if (!resp.IsSuccessStatusCode) throw new GarminApiException($"Garmin responded {(int)resp.StatusCode}.", resp.StatusCode);
        return await resp.Content.ReadAsByteArrayAsync(ct);
    }

    public async Task<string> GetDisplayNameAsync(CancellationToken ct)
    {
        if (_displayName is not null) return _displayName;
        var prof = await GetJsonAsync("userprofile-service/socialProfile", null, ct);
        return _displayName = prof?["displayName"]?.GetValue<string>() ?? throw new GarminApiException("Could not read the Garmin profile.");
    }
}
