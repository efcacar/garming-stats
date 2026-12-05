using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace GarminStats.Api.Data;

public class AppDbContext(DbContextOptions<AppDbContext> options)
    : IdentityUserContext<AppUser, Guid>(options), Microsoft.AspNetCore.DataProtection.EntityFrameworkCore.IDataProtectionKeyContext
{
    public DbSet<Microsoft.AspNetCore.DataProtection.EntityFrameworkCore.DataProtectionKey> DataProtectionKeys => Set<Microsoft.AspNetCore.DataProtection.EntityFrameworkCore.DataProtectionKey>();
    public DbSet<UserSettings> UserSettings => Set<UserSettings>();
    public DbSet<GarminConnection> GarminConnections => Set<GarminConnection>();
    public DbSet<Activity> Activities => Set<Activity>();
    public DbSet<ActivityDetail> ActivityDetails => Set<ActivityDetail>();
    public DbSet<SleepEntry> SleepEntries => Set<SleepEntry>();
    public DbSet<WeightEntry> WeightEntries => Set<WeightEntry>();
    public DbSet<GearItem> GearItems => Set<GearItem>();
    public DbSet<UserRecords> UserRecords => Set<UserRecords>();
    public DbSet<SyncToken> SyncTokens => Set<SyncToken>();
    public DbSet<Invitation> Invitations => Set<Invitation>();
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        base.OnModelCreating(b);

        b.Entity<AppUser>(e =>
        {
            e.ToTable("users");
            e.Property(u => u.DisplayName).HasMaxLength(100);
        });
        b.Entity<IdentityUserClaim<Guid>>().ToTable("user_claims");
        b.Entity<IdentityUserLogin<Guid>>().ToTable("user_logins");
        b.Entity<IdentityUserToken<Guid>>().ToTable("user_tokens");

        b.Entity<UserSettings>(e =>
        {
            e.ToTable("user_settings");
            e.HasKey(s => s.UserId);
            e.HasOne<AppUser>().WithOne().HasForeignKey<UserSettings>(s => s.UserId).OnDelete(DeleteBehavior.Cascade);
            e.Property(s => s.Theme).HasMaxLength(10);
            e.Property(s => s.PrimaryColor).HasMaxLength(7);
            e.Property(s => s.UiPreferences).HasColumnType("jsonb");
        });

        b.Entity<GarminConnection>(e =>
        {
            e.ToTable("garmin_connections");
            e.HasKey(x => x.UserId);
            e.HasOne<AppUser>().WithOne().HasForeignKey<GarminConnection>(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
            e.Property(x => x.Status).HasMaxLength(20);
            e.Property(x => x.GarminDisplayName).HasMaxLength(200);
            e.Property(x => x.LastSyncError).HasMaxLength(500);
        });

        b.Entity<Activity>(e =>
        {
            e.ToTable("activities");
            e.HasKey(x => new { x.UserId, x.Id });
            e.HasOne<AppUser>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
            e.Property(x => x.Summary).HasColumnType("jsonb");
            e.Property(x => x.Sport).HasMaxLength(20);
            e.Property(x => x.Title).HasMaxLength(500);
            e.HasIndex(x => new { x.UserId, x.StartTime });
        });

        b.Entity<ActivityDetail>(e =>
        {
            e.ToTable("activity_details");
            e.HasKey(x => new { x.UserId, x.ActivityId });
            e.HasOne<Activity>().WithOne().HasForeignKey<ActivityDetail>(x => new { x.UserId, x.ActivityId }).OnDelete(DeleteBehavior.Cascade);
            e.Property(x => x.Data).HasColumnType("jsonb");
        });

        b.Entity<SleepEntry>(e =>
        {
            e.ToTable("sleep_entries");
            e.HasKey(x => new { x.UserId, x.Date });
            e.HasOne<AppUser>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
            e.Property(x => x.Data).HasColumnType("jsonb");
        });
        b.Entity<WeightEntry>(e =>
        {
            e.ToTable("weight_entries");
            e.HasKey(x => new { x.UserId, x.Date });
            e.HasOne<AppUser>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
            e.Property(x => x.Data).HasColumnType("jsonb");
        });
        b.Entity<GearItem>(e =>
        {
            e.ToTable("gear_items");
            e.HasKey(x => new { x.UserId, x.Uuid });
            e.HasOne<AppUser>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
            e.Property(x => x.Uuid).HasMaxLength(100);
            e.Property(x => x.Data).HasColumnType("jsonb");
        });
        b.Entity<UserRecords>(e =>
        {
            e.ToTable("user_records");
            e.HasKey(x => x.UserId);
            e.HasOne<AppUser>().WithOne().HasForeignKey<UserRecords>(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
            e.Property(x => x.Data).HasColumnType("jsonb");
        });
        b.Entity<SyncToken>(e =>
        {
            e.ToTable("sync_tokens");
            e.HasKey(x => x.UserId);
            e.HasOne<AppUser>().WithOne().HasForeignKey<SyncToken>(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
            e.Property(x => x.TokenHash).HasMaxLength(64);
            e.HasIndex(x => x.TokenHash).IsUnique();
        });
        b.Entity<Invitation>(e =>
        {
            e.ToTable("invitations");
            e.HasKey(x => x.Id);
            e.Property(x => x.TokenHash).HasMaxLength(64);
            e.Property(x => x.Email).HasMaxLength(254);
            e.HasIndex(x => x.TokenHash).IsUnique();
            e.HasOne<AppUser>().WithMany().HasForeignKey(x => x.CreatedByUserId).OnDelete(DeleteBehavior.Cascade);
        });
        b.Entity<RefreshToken>(e =>
        {
            e.ToTable("refresh_tokens");
            e.HasKey(x => x.Id);
            e.Property(x => x.TokenHash).HasMaxLength(64);
            e.Property(x => x.UserAgent).HasMaxLength(200);
            e.HasIndex(x => x.FamilyId);
            e.HasIndex(x => x.UserId);
            e.HasOne<AppUser>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        });
    }
}
