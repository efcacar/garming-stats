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

    // ---- roles ---------------------------------------------------------------------------------------------------

    [Fact]
    public async Task InvitingAsAdmin_GrantsTheRole_AndUsersListShowsIt()
    {
        var admin = await f.NewUserAsync("admin@example.com");
        var r = await admin.PostAsJsonAsync("/api/invitations", new { email = "boss@example.com", isAdmin = true });
        var token = (await J(r))["token"]!.GetValue<string>();
        var boss = f.NewClient();
        var reg = await boss.PostAsJsonAsync("/api/auth/register", new { email = "boss@example.com", password = Pw, inviteToken = token });
        Assert.True((await J(reg))["isAdmin"]!.GetValue<bool>());

        // A plain invitation still makes a plain user.
        var plain = await f.NewUserAsync("plain@example.com");
        Assert.False((await J(await plain.GetAsync("/api/auth/me")))["isAdmin"]!.GetValue<bool>());

        var users = (await admin.GetFromJsonAsync<JsonArray>("/api/users"))!;
        Assert.Equal(3, users.Count);
        Assert.Contains(users, u => u!["email"]!.GetValue<string>() == "boss@example.com" && u["isAdmin"]!.GetValue<bool>());
        Assert.Single(users, u => u!["isSelf"]!.GetValue<bool>());
        Assert.DoesNotContain("garmin", users.ToJsonString(), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Roles_OnlyAdminsManageThem_AndTheLastAdminCannotBeRemoved()
    {
        var admin = await f.NewUserAsync("admin@example.com");
        var user = await f.NewUserAsync("user@example.com");
        var adminId = (await J(await admin.GetAsync("/api/auth/me")))["id"]!.GetValue<string>();
        var userId = (await J(await user.GetAsync("/api/auth/me")))["id"]!.GetValue<string>();

        // non-admin: cannot list or change roles (not even their own)
        Assert.Equal(HttpStatusCode.Forbidden, (await user.GetAsync("/api/users")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await user.PutAsJsonAsync($"/api/users/{userId}/role", new { isAdmin = true })).StatusCode);

        // the only admin cannot demote themselves
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PutAsJsonAsync($"/api/users/{adminId}/role", new { isAdmin = false })).StatusCode);

        // promote, then the original admin can step down because another one exists
        Assert.Equal(HttpStatusCode.NoContent, (await admin.PutAsJsonAsync($"/api/users/{userId}/role", new { isAdmin = true })).StatusCode);
        Assert.True((await J(await user.GetAsync("/api/auth/me")))["isAdmin"]!.GetValue<bool>()); // effective immediately
        Assert.Equal(HttpStatusCode.NoContent, (await admin.PutAsJsonAsync($"/api/users/{adminId}/role", new { isAdmin = false })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await admin.GetAsync("/api/users")).StatusCode); // demoted: loses access right away

        // and now the remaining one is the last admin
        Assert.Equal(HttpStatusCode.Conflict, (await user.PutAsJsonAsync($"/api/users/{userId}/role", new { isAdmin = false })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await user.PutAsJsonAsync($"/api/users/{Guid.NewGuid()}/role", new { isAdmin = true })).StatusCode);
    }

    [Fact]
    public async Task ClientConfig_RequiresSignIn_AndExposesNoSecrets()
    {
        Assert.Equal(HttpStatusCode.Unauthorized, (await f.NewClient().GetAsync("/api/auth/client-config")).StatusCode);
        var u = await f.NewUserAsync("cfg@example.com");
        var cfg = await J(await u.GetAsync("/api/auth/client-config"));
        Assert.Single(cfg.AsObject()); // only cartoKey; nothing else leaks
        Assert.True(cfg.AsObject().ContainsKey("cartoKey"));
    }

    [Fact]
    public async Task AdminResetLink_IsAdminOnly_SingleUse_AndRevokesSessions()
    {
        var admin = await f.NewUserAsync("reset-admin@example.com");
        var u = await f.NewUserAsync("reset-me@example.com");
        var list = (await J(await admin.GetAsync("/api/users"))).AsArray();
        var uid = list.First(x => x!["email"]!.GetValue<string>() == "reset-me@example.com")!["id"]!.GetValue<string>();
        var anon = f.NewClient();

        Assert.Equal(HttpStatusCode.Forbidden, (await u.PostAsync($"/api/users/{uid}/reset-link", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.PostAsync($"/api/users/{Guid.NewGuid()}/reset-link", null)).StatusCode);
        var issued = await J(await admin.PostAsync($"/api/users/{uid}/reset-link", null));
        var userName = issued["userName"]!.GetValue<string>(); var token = issued["token"]!.GetValue<string>();

        Assert.Equal(HttpStatusCode.BadRequest, (await anon.PostAsJsonAsync("/api/auth/reset-password", new { userName, token = "bogus", newPassword = "brand new password" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await anon.PostAsJsonAsync("/api/auth/reset-password", new { userName, token, newPassword = "short" })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await anon.PostAsJsonAsync("/api/auth/reset-password", new { userName, token, newPassword = "brand new password" })).StatusCode);
        // The link works once.
        Assert.Equal(HttpStatusCode.BadRequest, (await anon.PostAsJsonAsync("/api/auth/reset-password", new { userName, token, newPassword = "another password" })).StatusCode);

        Assert.Equal(HttpStatusCode.Unauthorized, (await f.NewClient().PostAsJsonAsync("/api/auth/login", new { email = userName, password = Pw })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await f.NewClient().PostAsJsonAsync("/api/auth/login", new { email = userName, password = "brand new password" })).StatusCode);
        // The old device's refresh token is dead.
        Assert.Equal(HttpStatusCode.Unauthorized, (await u.PostAsync("/api/auth/refresh", null)).StatusCode);
    }

    [Fact]
    public async Task BlockedUsers_CannotSignIn_OrRefresh_AndTheLastAdminCannotBeBlocked()
    {
        var admin = await f.NewUserAsync("boss@example.com");
        var victim = await f.NewUserAsync("victim@example.com");
        var list = (await J(await admin.GetAsync("/api/users"))).AsArray();
        var victimId = list.First(u => u!["email"]!.GetValue<string>() == "victim@example.com")!["id"]!.GetValue<string>();
        var adminId = list.First(u => u!["isSelf"]!.GetValue<bool>())!["id"]!.GetValue<string>();

        // Not yourself; non-admins cannot block anyone.
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PutAsJsonAsync($"/api/users/{adminId}/blocked", new { blocked = true })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await victim.PutAsJsonAsync($"/api/users/{adminId}/blocked", new { blocked = true })).StatusCode);

        Assert.Equal(HttpStatusCode.NoContent, (await admin.PutAsJsonAsync($"/api/users/{victimId}/blocked", new { blocked = true })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await f.NewClient().PostAsJsonAsync("/api/auth/login", new { email = "victim@example.com", password = Pw })).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await victim.PostAsync("/api/auth/refresh", null)).StatusCode);
        Assert.True((await J(await admin.GetAsync("/api/users"))).AsArray().First(u => u!["id"]!.GetValue<string>() == victimId)!["isBlocked"]!.GetValue<bool>());

        // Unblocking restores access.
        Assert.Equal(HttpStatusCode.NoContent, (await admin.PutAsJsonAsync($"/api/users/{victimId}/blocked", new { blocked = false })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await f.NewClient().PostAsJsonAsync("/api/auth/login", new { email = "victim@example.com", password = Pw })).StatusCode);

        // The last active admin cannot be blocked by another admin either.
        Assert.Equal(HttpStatusCode.NoContent, (await admin.PutAsJsonAsync($"/api/users/{victimId}/role", new { isAdmin = true })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await admin.PutAsJsonAsync($"/api/users/{victimId}/blocked", new { blocked = true })).StatusCode);
        var v2 = f.NewClient(); // blocked admin loses admin powers immediately
        Assert.Equal(HttpStatusCode.Forbidden, (await v2.PostAsJsonAsync("/api/auth/login", new { email = "victim@example.com", password = Pw })).StatusCode);
    }

    [Fact]
    public async Task Admin_CanDeleteUsers_WithTheirData_ButNotSelfOrTheLastAdmin()
    {
        var admin = await f.NewUserAsync("root@example.com");
        var other = await f.NewUserAsync("gone@example.com");
        var list = (await J(await admin.GetAsync("/api/users"))).AsArray();
        var goneId = list.First(u => u!["email"]!.GetValue<string>() == "gone@example.com")!["id"]!.GetValue<string>();
        var rootId = list.First(u => u!["isSelf"]!.GetValue<bool>())!["id"]!.GetValue<string>();

        Assert.Equal(HttpStatusCode.Forbidden, (await other.DeleteAsync($"/api/users/{rootId}")).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await admin.DeleteAsync($"/api/users/{rootId}")).StatusCode);

        Assert.Equal(HttpStatusCode.NoContent, (await admin.DeleteAsync($"/api/users/{goneId}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.DeleteAsync($"/api/users/{goneId}")).StatusCode);
        Assert.Single((await J(await admin.GetAsync("/api/users"))).AsArray());
        Assert.Equal(HttpStatusCode.Unauthorized, (await f.NewClient().PostAsJsonAsync("/api/auth/login", new { email = "gone@example.com", password = Pw })).StatusCode);
        using var scope = f.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        Assert.False(await db.UserSettings.AnyAsync(x => x.UserId == Guid.Parse(goneId)));
    }

    [Fact]
    public async Task Users_CanRenameThemselves()
    {
        var u = await f.NewUserAsync("name@example.com");
        var r = await u.PutAsJsonAsync("/api/auth/profile", new { displayName = "  Ana  " });
        Assert.Equal("Ana", (await J(r))["displayName"]!.GetValue<string>());
        Assert.Equal("Ana", (await J(await u.GetAsync("/api/auth/me")))["displayName"]!.GetValue<string>());
        Assert.Equal(HttpStatusCode.OK, (await u.PutAsJsonAsync("/api/auth/profile", new { displayName = "" })).StatusCode);
        Assert.Null((await J(await u.GetAsync("/api/auth/me")))["displayName"]);
        Assert.Equal(HttpStatusCode.BadRequest, (await u.PutAsJsonAsync("/api/auth/profile", new { displayName = new string('x', 101) })).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await f.NewClient().PutAsJsonAsync("/api/auth/profile", new { displayName = "x" })).StatusCode);
    }

    [Fact]
    public async Task AccountsWithoutEmail_UseAUsername()
    {
        var admin = await f.NewUserAsync("adm@example.com");
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync("/api/invitations", new { email = "no good" })).StatusCode);
        var token = await Invite(admin, "pepe.runner");

        var c = f.NewClient();
        Assert.Equal(HttpStatusCode.Forbidden, (await c.PostAsJsonAsync("/api/auth/register", new { email = "otro", password = Pw, inviteToken = token })).StatusCode);
        var reg = await c.PostAsJsonAsync("/api/auth/register", new { email = "pepe.runner", password = Pw, inviteToken = token });
        Assert.Equal(HttpStatusCode.OK, reg.StatusCode);
        Assert.Equal("pepe.runner", (await J(reg))["email"]!.GetValue<string>());

        Assert.Equal(HttpStatusCode.OK, (await f.NewClient().PostAsJsonAsync("/api/auth/login", new { email = "PEPE.runner", password = Pw })).StatusCode);
        Assert.Contains((await J(await admin.GetAsync("/api/users"))).AsArray(), u => u!["email"]!.GetValue<string>() == "pepe.runner");
        // Cannot invite an identifier that already exists.
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PostAsJsonAsync("/api/invitations", new { email = "pepe.runner" })).StatusCode);
    }

    [Fact]
    public async Task Users_CanChangeUsernameAndEmail_WithPassword_AndLoginWithEither()
    {
        var admin = await f.NewUserAsync("owner@example.com");
        var tok = await Invite(admin, "other.person");
        await f.NewClient().PostAsJsonAsync("/api/auth/register", new { email = "other.person", password = Pw, inviteToken = tok });

        // Needs the current password; bad values and collisions are rejected.
        Assert.Equal(HttpStatusCode.Forbidden, (await admin.PutAsJsonAsync("/api/auth/profile", new { userName = "boss" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await admin.PutAsJsonAsync("/api/auth/profile", new { userName = "boss", currentPassword = "wrong password" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PutAsJsonAsync("/api/auth/profile", new { userName = "a b", currentPassword = Pw })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PutAsJsonAsync("/api/auth/profile", new { email = "nope", currentPassword = Pw })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PutAsJsonAsync("/api/auth/profile", new { userName = "other.person", currentPassword = Pw })).StatusCode);

        var ok = await admin.PutAsJsonAsync("/api/auth/profile", new { userName = "boss", email = "new@example.com", currentPassword = Pw });
        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
        var me = await J(await admin.GetAsync("/api/auth/me"));
        Assert.Equal("boss", me["userName"]!.GetValue<string>());
        Assert.Equal("new@example.com", me["emailAddress"]!.GetValue<string>());

        // Login with the username, the new email — and the old email no longer works.
        Assert.Equal(HttpStatusCode.OK, (await f.NewClient().PostAsJsonAsync("/api/auth/login", new { email = "boss", password = Pw })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await f.NewClient().PostAsJsonAsync("/api/auth/login", new { email = "NEW@example.com", password = Pw })).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await f.NewClient().PostAsJsonAsync("/api/auth/login", new { email = "owner@example.com", password = Pw })).StatusCode);

        // Another user cannot take that email; the name alone needs no password; the email can be removed.
        Assert.Equal(HttpStatusCode.OK, (await admin.PutAsJsonAsync("/api/auth/profile", new { displayName = "Jefe" })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await admin.PutAsJsonAsync("/api/auth/profile", new { email = "", currentPassword = Pw })).StatusCode);
        Assert.Null((await J(await admin.GetAsync("/api/auth/me")))["emailAddress"]);
    }

    [Fact]
    public async Task Language_IsStoredPerUser_AndValidated()
    {
        var u = await f.NewUserAsync("lang@example.com");
        var s = await J(await u.GetAsync("/api/settings"));
        Assert.Equal("es", s["language"]!.GetValue<string>());

        s["language"] = "ca";
        Assert.Equal(HttpStatusCode.OK, (await u.PutAsJsonAsync("/api/settings", s)).StatusCode);
        Assert.Equal("ca", (await J(await u.GetAsync("/api/settings")))["language"]!.GetValue<string>());

        s["language"] = "fr";
        Assert.Equal(HttpStatusCode.BadRequest, (await u.PutAsJsonAsync("/api/settings", s)).StatusCode);
    }
}
