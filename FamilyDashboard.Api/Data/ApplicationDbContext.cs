using FamilyDashboard.Api.Entities;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace FamilyDashboard.Api.Data;

public class ApplicationDbContext(DbContextOptions<ApplicationDbContext> options)
    : IdentityDbContext<IdentityUser>(options)
{
    public DbSet<SmartThingsCredential> SmartThingsCredentials => Set<SmartThingsCredential>();
    public DbSet<CalendarPreferencesEntity> CalendarPreferences => Set<CalendarPreferencesEntity>();
    public DbSet<HomeworkChild> HomeworkChildren => Set<HomeworkChild>();
    public DbSet<NfcTag> NfcTags => Set<NfcTag>();
    public DbSet<HomeworkSession> HomeworkSessions => Set<HomeworkSession>();
    public DbSet<HomeworkSettings> HomeworkSettings => Set<HomeworkSettings>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        builder.Entity<SmartThingsCredential>(entity =>
        {
            entity.HasKey(x => x.UserId);
            entity.Property(x => x.ProtectedToken).IsRequired();
            entity.Property(x => x.UpdatedUtc).IsRequired();

            entity.HasOne<IdentityUser>()
                .WithOne()
                .HasForeignKey<SmartThingsCredential>(x => x.UserId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<CalendarPreferencesEntity>(entity =>
        {
            entity.ToTable("CalendarPreferences");
            entity.HasKey(x => x.PreferenceKey);
            entity.Property(x => x.PreferenceKey).HasMaxLength(64);
            entity.Property(x => x.PreferencesJson).IsRequired();
            entity.Property(x => x.UpdatedUtc).IsRequired();
        });

        builder.Entity<HomeworkChild>(e =>
        {
            e.ToTable("HomeworkChildren");
            e.Property(x => x.Name).HasMaxLength(64).IsRequired();
        });

        builder.Entity<NfcTag>(e =>
        {
            e.ToTable("NfcTags");
            e.Property(x => x.Uid).HasMaxLength(64).IsRequired();
            e.HasIndex(x => x.Uid).IsUnique();
            e.HasOne(x => x.Child).WithMany(c => c.Tags)
                .HasForeignKey(x => x.ChildId).OnDelete(DeleteBehavior.SetNull);
        });

        builder.Entity<HomeworkSession>(e =>
        {
            e.ToTable("HomeworkSessions");
            e.Property(x => x.LocalDate).HasMaxLength(10).IsRequired();
            e.HasIndex(x => new { x.ChildId, x.LocalDate });
            e.HasOne(x => x.Child).WithMany(c => c.Sessions)
                .HasForeignKey(x => x.ChildId).OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<HomeworkSettings>(e => e.ToTable("HomeworkSettings"));
    }
}
