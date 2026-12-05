using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;

namespace GarminStats.Api.Garmin;

public record LoginResult(string Status, string? Tokens, string? SessionId);

public class GarminLoginException(string message, int status) : Exception(message)
{
    public int Status { get; } = status;
}

/// <summary>Talks to the internal login microservice (see /garmin-auth). The password is forwarded once and never persisted.</summary>
public interface IGarminAuthClient
{
    Task<LoginResult> LoginAsync(string email, string password, CancellationToken ct);
    Task<LoginResult> VerifyMfaAsync(string sessionId, string code, CancellationToken ct);
}

public sealed class GarminAuthClient(HttpClient http, ILogger<GarminAuthClient> log) : IGarminAuthClient
{
    public Task<LoginResult> LoginAsync(string email, string password, CancellationToken ct) =>
        PostAsync("login", new { email, password }, ct);

    public Task<LoginResult> VerifyMfaAsync(string sessionId, string code, CancellationToken ct) =>
        PostAsync("mfa", new { sessionId, code }, ct);

    private async Task<LoginResult> PostAsync(string path, object body, CancellationToken ct)
    {
        HttpResponseMessage resp;
        try { resp = await http.PostAsJsonAsync(path, body, ct); }
        catch (HttpRequestException e)
        {
            log.LogError("Garmin login service unreachable: {Type}", e.GetType().Name); // never log the request
            throw new GarminLoginException("El servicio de inicio de sesión de Garmin no está disponible.", 503);
        }
        using (resp)
        {
            var json = await resp.Content.ReadFromJsonAsync<JsonNode>(ct);
            if (resp.IsSuccessStatusCode)
                return new LoginResult(json?["status"]?.GetValue<string>() ?? "error", json?["tokens"]?.GetValue<string>(), json?["sessionId"]?.GetValue<string>());
            var detail = json?["detail"]?.GetValue<string>() ?? "No se pudo iniciar sesión en Garmin.";
            var status = resp.StatusCode switch
            {
                HttpStatusCode.Unauthorized => 401,
                HttpStatusCode.TooManyRequests => 429,
                HttpStatusCode.Gone => 410,
                _ => 502,
            };
            throw new GarminLoginException(detail, status);
        }
    }
}
