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

/// <summary>A user's Garmin link. The password is never stored: only the OAuth tokens, AES-GCM encrypted.</summary>
public class GarminConnection
{
    public Guid UserId { get; set; }
    public string EncryptedTokens { get; set; } = "";
    public string? GarminDisplayName { get; set; }
    /// <summary>connected | reauth_required</summary>
    public string Status { get; set; } = "connected";
    public DateTime ConnectedAt { get; set; } = DateTime.UtcNow;
    public DateTime? LastSyncAt { get; set; }
    public string? LastSyncError { get; set; }
    public bool SyncRunning { get; set; }
    public DateTime? SyncStartedAt { get; set; }
    /// <summary>Bumped whenever synced data changes so the UI knows to reload.</summary>
    public int DataRevision { get; set; }
}

public class Activity
{
    public Guid UserId { get; set; }
    public long Id { get; set; }
    public DateTime StartTime { get; set; }   // local wall-clock time as reported by Garmin
    public string Sport { get; set; } = "other";
    public string Title { get; set; } = "";
    /// <summary>Normalized ActivitySummary as JSON (the shape the frontend consumes).</summary>
    public string Summary { get; set; } = "{}";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}

public class ActivityDetail
{
    public Guid UserId { get; set; }
    public long ActivityId { get; set; }
    /// <summary>Full normalized ActivityDetail as JSON (samples, laps, zones, route, gear, blocks).</summary>
    public string Data { get; set; } = "{}";
    /// <summary>False while some section failed to download; retried on the next sync.</summary>
    public bool Complete { get; set; }
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}

public class SleepEntry { public Guid UserId { get; set; } public DateOnly Date { get; set; } public string Data { get; set; } = "{}"; }
public class WeightEntry { public Guid UserId { get; set; } public DateOnly Date { get; set; } public string Data { get; set; } = "{}"; }
public class GearItem { public Guid UserId { get; set; } public string Uuid { get; set; } = ""; public string Data { get; set; } = "{}"; }

public class UserRecords
{
    public Guid UserId { get; set; }
    public string Data { get; set; } = "{}";
    public double? CurrentVo2Max { get; set; }
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}

/// <summary>Per-user token for triggering an external refresh (cron, shortcut...). Only its SHA-256 hash is stored.</summary>
public class SyncToken
{
    public Guid UserId { get; set; }
    public string TokenHash { get; set; } = "";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? LastUsedAt { get; set; }
}
