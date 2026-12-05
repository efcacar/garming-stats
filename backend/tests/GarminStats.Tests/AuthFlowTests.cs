using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using GarminStats.Api.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace GarminStats.Tests;

public class AuthFlowTests : IAsyncLifetime
{
    private readonly AppFixture f = new();
    public Task InitializeAsync() => ((IAsyncLifetime)f).InitializeAsync();
    public async Task DisposeAsync() => await ((IAsyncLifetime)f).DisposeAsync();

    private const string Pw = "correct horse battery";
    private static async Task<JsonNode> J(HttpResponseMessage r) => (await r.Content.ReadFromJsonAsync<JsonNode>())!;

    private async Task<string> Invite(HttpClient admin, string email)
    {
        var r = await admin.PostAsJsonAsync("/api/invitations", new { email });
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        return (await J(r))["token"]!.GetValue<string>();
    }

    [Fact]
    public async Task FirstAccountIsAdmin_ThenRegistrationRequiresAnInvitation()
    {
        var anon = f.NewClient();
        Assert.True((await J(await anon.GetAsync("/api/auth/config")))["bootstrap"]!.GetValue<bool>());

        var admin = await f.NewUserAsync("admin@example.com");
        Assert.True((await J(await admin.GetAsync("/api/auth/me")))["isAdmin"]!.GetValue<bool>());
        Assert.False((await J(await anon.GetAsync("/api/auth/config")))["bootstrap"]!.GetValue<bool>());

        // No invitation / bogus invitation: closed.
        var c = f.NewClient();
        Assert.Equal(HttpStatusCode.Forbidden, (await c.PostAsJsonAsync("/api/auth/register", new { email = "x@example.com", password = Pw })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await c.PostAsJsonAsync("/api/auth/register", new { email = "x@example.com", password = Pw, inviteToken = "gi_nope" })).StatusCode);
    }

    [Fact]
    public async Task Invitation_IsSingleUse_EmailBound_AndAdminOnly()
    {
        var admin = await f.NewUserAsync("admin@example.com");
        var token = await Invite(admin, "friend@example.com");

        var check = await f.NewClient().PostAsJsonAsync("/api/auth/invitation/check", new { token });
        Assert.Equal("friend@example.com", (await J(check))["email"]!.GetValue<string>());

        // A different email cannot use it.
        Assert.Equal(HttpStatusCode.Forbidden, (await f.NewClient().PostAsJsonAsync("/api/auth/register", new { email = "thief@example.com", password = Pw, inviteToken = token })).StatusCode);

        var friend = f.NewClient();
        var ok = await friend.PostAsJsonAsync("/api/auth/register", new { email = "FRIEND@example.com", password = Pw, inviteToken = token });
        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
        Assert.False((await J(ok))["isAdmin"]!.GetValue<bool>());

        // Used: gone for everyone.
        Assert.Equal(HttpStatusCode.NotFound, (await f.NewClient().PostAsJsonAsync("/api/auth/invitation/check", new { token })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await f.NewClient().PostAsJsonAsync("/api/auth/register", new { email = "friend@example.com", password = Pw, inviteToken = token })).StatusCode);

        // Non-admins cannot invite or list.
        Assert.Equal(HttpStatusCode.Forbidden, (await friend.PostAsJsonAsync("/api/invitations", new { email = "z@example.com" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await friend.GetAsync("/api/invitations")).StatusCode);
        // Already registered email cannot be invited again.
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PostAsJsonAsync("/api/invitations", new { email = "friend@example.com" })).StatusCode);
    }

    [Fact]
    public async Task Invitation_ExpiredOrRevoked_IsRejected_AndRawTokenIsNeverStored()
    {
        var admin = await f.NewUserAsync("admin@example.com");
        var expired = await Invite(admin, "late@example.com");
        var revoked = await Invite(admin, "gone@example.com");

        using (var scope = f.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            await db.Invitations.Where(i => i.Email == "late@example.com").ExecuteUpdateAsync(s => s.SetProperty(i => i.ExpiresAt, DateTime.UtcNow.AddMinutes(-1)));
            Assert.DoesNotContain(await db.Invitations.ToListAsync(), i => i.TokenHash.StartsWith("gi_"));
        }
        var id = (await admin.GetFromJsonAsync<JsonArray>("/api/invitations"))!.First(i => i!["email"]!.GetValue<string>() == "gone@example.com")!["id"]!.GetValue<string>();
        Assert.Equal(HttpStatusCode.NoContent, (await admin.DeleteAsync($"/api/invitations/{id}")).StatusCode);

        foreach (var (email, token) in new[] { ("late@example.com", expired), ("gone@example.com", revoked) })
            Assert.Equal(HttpStatusCode.Forbidden, (await f.NewClient().PostAsJsonAsync("/api/auth/register", new { email, password = Pw, inviteToken = token })).StatusCode);
    }

    // ---- refresh tokens ------------------------------------------------------------------------------------------

    private static string Cookie(HttpResponseMessage r, string name) =>
        r.Headers.GetValues("Set-Cookie").Select(c => c.Split(';')[0]).First(c => c.StartsWith(name + "="));

    private HttpClient RawClient()
    {
        var c = f.CreateClient(new Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactoryClientOptions { HandleCookies = false, AllowAutoRedirect = false });
        c.DefaultRequestHeaders.Add("X-Requested-With", "XMLHttpRequest");
        return c;
    }

    private static async Task<HttpResponseMessage> With(HttpClient c, HttpMethod m, string url, params string[] cookies)
    {
        var req = new HttpRequestMessage(m, url);
        if (cookies.Length > 0) req.Headers.Add("Cookie", string.Join("; ", cookies));
        return await c.SendAsync(req);
    }

    [Fact]
    public async Task Refresh_RestoresTheSessionWithoutLoggingInAgain_AndRotates()
    {
        await f.NewUserAsync("a@example.com");
        var c = RawClient();
        var login = await c.PostAsJsonAsync("/api/auth/login", new { email = "a@example.com", password = Pw });
        var refresh1 = Cookie(login, "gs_refresh");

        // Access cookie gone (expired): protected endpoints say 401...
        Assert.Equal(HttpStatusCode.Unauthorized, (await With(c, HttpMethod.Get, "/api/auth/me")).StatusCode);
        // ...but the refresh cookie alone brings the session back.
        var r = await With(c, HttpMethod.Post, "/api/auth/refresh", refresh1);
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        var access2 = Cookie(r, "gs_session");
        var refresh2 = Cookie(r, "gs_refresh");
        Assert.NotEqual(refresh1, refresh2);
        Assert.Equal(HttpStatusCode.OK, (await With(c, HttpMethod.Get, "/api/auth/me", access2)).StatusCode);

        // Only the hash is stored.
        using var scope = f.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var secret = refresh2.Split('=')[1].Split('.')[1];
        Assert.DoesNotContain(await db.RefreshTokens.ToListAsync(), t => t.TokenHash == secret);
    }

    [Fact]
    public async Task Refresh_ReuseOfARotatedToken_RevokesTheWholeFamily()
    {
        await f.NewUserAsync("a@example.com");
        var c = RawClient();
        var login = await c.PostAsJsonAsync("/api/auth/login", new { email = "a@example.com", password = Pw });
        var stolen = Cookie(login, "gs_refresh");
        var rotated = Cookie(await With(c, HttpMethod.Post, "/api/auth/refresh", stolen), "gs_refresh");

        // The attacker replays the old token (grace is 0 in tests): rejected...
        Assert.Equal(HttpStatusCode.Unauthorized, (await With(c, HttpMethod.Post, "/api/auth/refresh", stolen)).StatusCode);
        // ...and the legitimate, newer token dies with the family.
        Assert.Equal(HttpStatusCode.Unauthorized, (await With(c, HttpMethod.Post, "/api/auth/refresh", rotated)).StatusCode);
    }

    [Fact]
    public async Task Refresh_FailsAfterLogout_Expiry_PasswordChange_AndGarbage()
    {
        await f.NewUserAsync("a@example.com");
        var c = RawClient();

        // logout revokes
        var login = await c.PostAsJsonAsync("/api/auth/login", new { email = "a@example.com", password = Pw });
        var refresh = Cookie(login, "gs_refresh");
        var access = Cookie(login, "gs_session");
        Assert.Equal(HttpStatusCode.NoContent, (await With(c, HttpMethod.Post, "/api/auth/logout", refresh, access)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await With(c, HttpMethod.Post, "/api/auth/refresh", refresh)).StatusCode);

        // expiry
        login = await c.PostAsJsonAsync("/api/auth/login", new { email = "a@example.com", password = Pw });
        refresh = Cookie(login, "gs_refresh");
        using (var scope = f.Services.CreateScope())
            await scope.ServiceProvider.GetRequiredService<AppDbContext>().RefreshTokens.ExecuteUpdateAsync(s => s.SetProperty(t => t.ExpiresAt, DateTime.UtcNow.AddMinutes(-1)));
        Assert.Equal(HttpStatusCode.Unauthorized, (await With(c, HttpMethod.Post, "/api/auth/refresh", refresh)).StatusCode);

        // password change kills other devices' refresh tokens
        var other = Cookie(await c.PostAsJsonAsync("/api/auth/login", new { email = "a@example.com", password = Pw }), "gs_refresh");
        var here = await c.PostAsJsonAsync("/api/auth/login", new { email = "a@example.com", password = Pw });
        var change = new HttpRequestMessage(HttpMethod.Post, "/api/auth/change-password") { Content = JsonContent.Create(new { currentPassword = Pw, newPassword = "another long passphrase" }) };
        change.Headers.Add("Cookie", Cookie(here, "gs_session"));
        Assert.Equal(HttpStatusCode.NoContent, (await c.SendAsync(change)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await With(c, HttpMethod.Post, "/api/auth/refresh", other)).StatusCode);

        // garbage
        foreach (var junk in new[] { "gs_refresh=", "gs_refresh=abc", "gs_refresh=" + new string('a', 32) + ".zzz", "gs_refresh=" + new string('a', 500) })
            Assert.Equal(HttpStatusCode.Unauthorized, (await With(c, HttpMethod.Post, "/api/auth/refresh", junk)).StatusCode);
        // no CSRF header -> blocked before anything else
        var noHeader = f.CreateClient(new Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactoryClientOptions { HandleCookies = false });
        Assert.Equal(HttpStatusCode.Forbidden, (await noHeader.PostAsync("/api/auth/refresh", null)).StatusCode);
    }
}
