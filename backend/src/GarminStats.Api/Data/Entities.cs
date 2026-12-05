using Microsoft.AspNetCore.Identity;

namespace GarminStats.Api.Data;

public class AppUser : IdentityUser<Guid>
{
    public string? DisplayName { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

/// <summary>Per-user physiological settings and UI preferences (1:1 with the user).</summary>
public class UserSettings
{
    public Guid UserId { get; set; }
    public int MaxHr { get; set; } = 185;
    public int Ftp { get; set; } = 250;
    public int LthrRunning { get; set; } = 165;
    public int ThresholdPace { get; set; } = 270; // seconds per km
    public DateOnly? FtpDate { get; set; }
    public string Theme { get; set; } = "dark";
    public string PrimaryColor { get; set; } = "#3b82f6";
    /// <summary>Free-form UI preferences (jsonb), e.g. weekly summary metrics.</summary>
    public string UiPreferences { get; set; } = "{}";
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}
