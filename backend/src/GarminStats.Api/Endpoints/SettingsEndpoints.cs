using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using GarminStats.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace GarminStats.Api.Endpoints;

public record SettingsDto(
    [property: Range(100, 230)] int MaxHR,
    [property: Range(50, 600)] int Ftp,
    [property: Range(80, 220)] int LthrRunning,
    [property: Range(120, 900)] int ThresholdPace,
    DateOnly? FtpDate,
    [property: RegularExpression("^(dark|light|system)$")] string Theme,
    [property: RegularExpression("^#[0-9a-fA-F]{6}$")] string PrimaryColor,
    JsonElement? UiPreferences,
    [property: RegularExpression("^(es|en|ca)$")] string Language = "es");

public static class SettingsEndpoints
{
    private const int MaxPreferencesBytes = 16 * 1024;

    public static void MapSettings(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/settings").RequireAuthorization();

        g.MapGet("", async (System.Security.Claims.ClaimsPrincipal user, AppDbContext db) =>
        {
            var s = await db.UserSettings.AsNoTracking().FirstOrDefaultAsync(x => x.UserId == user.UserId()) ?? new UserSettings();
            return Results.Ok(ToDto(s));
        });

        g.MapPut("", async (SettingsDto dto, System.Security.Claims.ClaimsPrincipal user, AppDbContext db) =>
        {
            if (Common.Validate(dto) is { } invalid) return invalid;
            string prefs = "{}";
            if (dto.UiPreferences is { ValueKind: JsonValueKind.Object } p)
            {
                prefs = p.GetRawText();
                if (prefs.Length > MaxPreferencesBytes) return Results.BadRequest(new { error = "Preferences are too large." });
            }
            var id = user.UserId();
            var s = await db.UserSettings.FirstOrDefaultAsync(x => x.UserId == id);
            if (s is null) { s = new UserSettings { UserId = id }; db.UserSettings.Add(s); }
            s.MaxHr = dto.MaxHR; s.Ftp = dto.Ftp; s.LthrRunning = dto.LthrRunning; s.ThresholdPace = dto.ThresholdPace;
            s.FtpDate = dto.FtpDate; s.Theme = dto.Theme; s.PrimaryColor = dto.PrimaryColor; s.Language = dto.Language;
            s.UiPreferences = prefs; s.UpdatedAt = DateTime.UtcNow;
            await db.SaveChangesAsync();
            return Results.Ok(ToDto(s));
        });
    }

    public static SettingsDto ToDto(UserSettings s) => new(
        s.MaxHr, s.Ftp, s.LthrRunning, s.ThresholdPace, s.FtpDate, s.Theme, s.PrimaryColor,
        JsonDocument.Parse(s.UiPreferences).RootElement.Clone(), s.Language);
}
