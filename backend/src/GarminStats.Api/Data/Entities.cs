using Microsoft.AspNetCore.Identity;

namespace GarminStats.Api.Data;

public class AppUser : IdentityUser<Guid>
{
    public string? DisplayName { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    /// <summary>Can invite other users. The first account of an instance is the admin.</summary>
    public bool IsAdmin { get; set; }
    /// <summary>Blocked by an administrator: cannot sign in, refresh a session or sync.</summary>
    public bool IsBlocked { get; set; }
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
    public string Theme { get; set; } = "system";
    public string PrimaryColor { get; set; } = "#3b82f6";
    /// <summary>UI language: es | en | ca (Valencià).</summary>
    public string Language { get; set; } = "es";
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
    /// <summary>Live progress of the running sync: phase (listing|details|health), items done and total (0 = unknown).</summary>
    public string? SyncPhase { get; set; }
    public int SyncDone { get; set; }
    public int SyncTotal { get; set; }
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

/// <summary>Single-use, expiring, email-bound invitation. Registration is impossible without one (except the first account).</summary>
public class Invitation
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public string TokenHash { get; set; } = "";
    public string Email { get; set; } = "";
    public Guid CreatedByUserId { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime ExpiresAt { get; set; }
    public DateTime? UsedAt { get; set; }
    public Guid? UsedByUserId { get; set; }
    public DateTime? RevokedAt { get; set; }
    /// <summary>Role the invited person gets when they register.</summary>
    public bool IsAdmin { get; set; }
}

/// <summary>
/// Rotating refresh token. Only the SHA-256 of the secret is stored. Each use issues a new token in the same family;
/// presenting an already-used token outside the grace window means theft, and the whole family is revoked.
/// </summary>
public class RefreshToken
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public Guid UserId { get; set; }
    public Guid FamilyId { get; set; }
    public string TokenHash { get; set; } = "";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    /// <summary>Start of the family (login time): caps the total session length no matter how often it is rotated.</summary>
    public DateTime FamilyStartedAt { get; set; } = DateTime.UtcNow;
    public DateTime ExpiresAt { get; set; }
    public DateTime? UsedAt { get; set; }
    public DateTime? RevokedAt { get; set; }
    public string? UserAgent { get; set; }
}
