# NFC homework timer and screen-time rewards

This is the design and build plan for tap-to-start homework timers and earned screen/Wii time on [pundj/family-dashboard](https://github.com/pundj/family-dashboard). A child taps an NTAG215 card on a USB keyboard-wedge reader attached to the Raspberry Pi wall display. Homework minutes reduce that child's daily screen-time budget.

Phase 1, the no-hardware MVP, is implemented on this branch. Phase 2 and Phase 3 are still unbuilt.

## Contents

- [Decisions and repo facts](#decisions-and-repo-facts)
- [Build order](#build-order)
- [Phase 1, file by file](#phase-1-file-by-file)
- [Child onboarding and management](#child-onboarding-and-management)
- [xUnit tests](#xunit-tests)
- [Phase 2: reader on the Pi](#phase-2-reader-on-the-pi)
- [Hardware options](#hardware-options)

## Decisions and repo facts

| Topic | Decision or finding |
| --- | --- |
| Wall display | Raspberry Pi with an open USB port |
| Reader and tags | 13.56 MHz USB keyboard-wedge reader, NTAG215 cards on retractable badge reels |
| Pause/resume | Parent-only, behind ASP.NET Identity sign-in |
| Database | SQLite at `App_Data/familydashboard.db`, confirmed to persist across Azure App Service redeploys |
| Reward | Earned = per-child budget (e.g. 60 min) minus whole minutes of homework, never below 0. Partial minutes are dropped, so 12 min 59 s counts as 12 min. |
| Child onboarding | Parent-only wizard in the Homework tab, behind ASP.NET Identity sign-in |
| Edge rules | 10 s double-tap cooldown, 2 min minimum session, PendingApproval before earned time counts, lost-card deactivation, 4:00 AM Central rollover, UTC storage |
| Auto-close | 9:00 PM Central. Open homework sessions close at 9:00 PM Central and go to PendingApproval for parent sign-off |

These repo facts were checked against `main` on Dec 31, 2026 (`main` was last pushed Dec 7, 2026). They shape the build:

- The API is `FamilyDashboard.Api` (.NET 10), which serves the Blazor WebAssembly client `FamilyDashboard.Blazor`. `ApplicationDbContext` extends `IdentityDbContext<IdentityUser>`.
- There are no EF Core migrations. Startup calls `EnsureCreated()`, then `CREATE TABLE IF NOT EXISTS CalendarPreferences`. `EnsureCreated()` does not add tables to a database that already exists, so the new homework tables need the same `IF NOT EXISTS` treatment.
- Existing endpoints are MVC controllers. `/api/me/smartthings/*` uses `[Authorize]`; `/api/calendar/preferences` is anonymous. `/api/auth/login`, `/api/auth/register`, `/api/auth/status` and `/api/auth/logout` already exist. Copy the sign-in form in `FamilyDashboard.Blazor/Modules/Tiles/SmartHome.razor`, which posts through `SmartThingsService` to `api/auth/login`.
- The sidebar tabs live in `FamilyDashboard.Blazor/Pages/Index.razor`: Smart Home, Weather, Calendar, plus Settings. Each tab is a button with `ChangeTab`, a `tab-pane`, and entries in `IsTabAvailable`. `GetDefaultTab` currently prefers Smart Home, then Weather, then Calendar. `?tab=` already selects a tab, which is what the Pi kiosk URL uses. Tab content components live under `FamilyDashboard.Blazor/Modules/Tiles/`.
- `FamilyDashboard.Blazor/src/js/index.js` is bundled by webpack into `FamilyDashboard.Blazor/wwwroot/dist/js/index.js` and exposes `window.familyDashboard`. The screensaver treats `keydown` as activity, but its dark overlay only wakes on a tap, Enter or Space. `resetInactivityTimer` and `wakeScreen` already exist in that file.
- `FamilyDashboard.Tests` is an executable (`OutputType` is `Exe`) that uses a small in-repo xUnit look-alike (`Xunit.cs`). `Assert` has `True`, `False`, `Equal`, `NotNull`, `Empty`, `Single` and `Collection`, and there is no `Throws`. The project has no `Microsoft.NET.Test.Sdk` package, so run tests with `dotnet run --project FamilyDashboard.Tests`. `FamilyDashboard.Tests.csproj` now references `Microsoft.EntityFrameworkCore.Sqlite` 10.0.2 so the homework tests can use in-memory SQLite. The in-repo runner creates a fresh test instance for each fact or theory row, matching xUnit isolation.


## Build order

Checklist status as of Dec 31, 2026: Phase 1 is implemented. Phase 2 and Phase 3 are not.


### Phase 1: MVP without hardware

- [x] Add HomeworkChild (including optional avatar, draft and removal fields), NfcTag, HomeworkSession and HomeworkSettings entities
- [x] Register the DbSets and mappings in ApplicationDbContext
- [x] Create the tables at startup with CREATE TABLE IF NOT EXISTS, and seed the settings row
- [x] Add IHomeworkClock, HomeworkDay (4:00 AM Central rollover) and HomeworkService (tap state machine, earned time with partial minutes dropped, auto-close)
- [x] Add HomeworkController: tap, simulate-tap, today, and parent-only pause, resume, approve, reject and deactivate
- [x] Add parent-only HomeworkChildrenController: create a draft child, start and monitor card capture, test and save the card, edit, replace a lost card and remove a child
- [x] Capture real and simulated taps during the 30-second registration window without starting or stopping a timer, and reject already registered cards
- [x] Register HomeworkService and the singleton NfcEnrollmentState in Program.cs
- [x] Add the Homework tab and Homework.razor with per-child cards and a Simulate tap button
- [x] Add parent sign-in on the tab, reusing the Smart Home login pattern
- [x] Add HomeworkChildren.razor under Manage children: name and optional color or avatar, daily budget, tap the new card, test the card, save
- [x] Add edit, replace lost card and remove (keep history) to the same Manage children panel
- [x] Add the keyboard-wedge listener in `FamilyDashboard.Blazor/src/js/index.js` (harmless until a reader is plugged in)
- [x] Add a `Microsoft.EntityFrameworkCore.Sqlite` package reference to `FamilyDashboard.Tests`, add timer and onboarding tests to `HomeworkServiceTests`, and run `dotnet run --project FamilyDashboard.Tests`
- [x] Sign in as a parent and add the first child through the wizard using simulated taps, then try the whole flow locally


### Phase 2: reader on the Pi

- [ ] Plug the reader into the Pi and confirm it shows up as a keyboard
- [ ] Tap each card into a text editor and record exactly what it types
- [ ] Start Chromium in kiosk mode on ?tab=homework and make sure the page has focus
- [ ] Sign in as a parent; add new children with the wizard, or use Replace card for children added with simulated cards
- [ ] Mount the badge reels and reader, then test start, stop, double-tap and screensaver wake
- [ ] Hide Simulate tap from children on the kiosk and restrict simulated taps to signed-in parents, who can still use them for testing


### Phase 3: history and polish

- [ ] Add GET /api/homework/history?from=&to= and a daily/weekly table per child
- [ ] Include removed children and their past sessions in history, labeled as removed
- [ ] Let a parent adjust the minutes when approving an auto-closed session
- [ ] Add a short beep or chime on tap, and a compact homework line on the screensaver
- [ ] Optional: round earned time down to 5-minute blocks, and school-day-only schedules


## Phase 1, file by file

Phase 1 is implemented from this design. The snippets below remain the file-by-file reference; the live code is the source of truth if a detail drifted during implementation.


### How a tap flows

1. **Reader types the UID and Enter.** The JS listener spots the fast burst and calls OnNfcScan(uid) in Blazor.
2. **Blazor posts /api/homework/tap.** The server normalizes the UID. If a parent has a card-registration window open, the tap is captured or tested there and never changes a timer.
3. **State machine decides.** The server looks up an active tag. No open session today: start. Running: stop into PendingApproval. Paused or PendingApproval: ignore with a message.
4. **Parent approves.** Only approved sessions count toward homework time. Add up the approved seconds for the day and drop any partial minute: 12 min 59 s counts as 12 min. Earned time is the budget minus those whole minutes and never goes below 0, so with a 60 min budget the child earns 48 min.

$$
earned = max(0, budget − floor(approved homework seconds ÷ 60))
$$


### Entities: FamilyDashboard.Api/Entities/HomeworkEntities.cs

Times are `DateTime` in UTC. Existing entities store `DateTimeOffset` values (`CalendarPreferencesEntity.UpdatedUtc`, `SmartThingsCredential.UpdatedUtc`) as SQLite TEXT. `LocalDate` is stored as a `yyyy-MM-dd` string so it sorts and compares cleanly.

```csharp
// FamilyDashboard.Api/Entities/HomeworkEntities.cs
namespace FamilyDashboard.Api.Entities;

public enum NfcTagRole { Child = 0, Parent = 1 }

public enum HomeworkSessionStatus
{
    Running = 0,
    Paused = 1,
    PendingApproval = 2,
    Approved = 3,
    Rejected = 4,
    Cancelled = 5
}

public class HomeworkChild
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public string Color { get; set; } = "#3788d8";
    public string? Avatar { get; set; }             // optional Font Awesome icon, e.g. "fa-cat"
    public int DailyBudgetMinutes { get; set; } = 60;
    public int SortOrder { get; set; }
    public bool IsActive { get; set; } = true;
    public bool IsDraft { get; set; }               // true until the parent tests the card and saves
    public DateTime? DeletedUtc { get; set; }       // soft removal; sessions stay for history
    public List<NfcTag> Tags { get; set; } = [];
    public List<HomeworkSession> Sessions { get; set; } = [];
}

public class NfcTag
{
    public int Id { get; set; }
    public string Uid { get; set; } = "";          // normalized: trimmed, upper-case, no separators
    public int? ChildId { get; set; }               // null for a parent tag
    public HomeworkChild? Child { get; set; }
    public NfcTagRole Role { get; set; } = NfcTagRole.Child;
    public string? Label { get; set; }
    public bool IsActive { get; set; } = true;      // false = lost/retired card
    public DateTimeOffset? LastTapUtc { get; set; } // drives the 10 s double-tap cooldown
}

public class HomeworkSession
{
    public int Id { get; set; }
    public int ChildId { get; set; }
    public HomeworkChild Child { get; set; } = null!;
    public string LocalDate { get; set; } = "";     // "yyyy-MM-dd" homework day (4:00 AM Central rollover)
    public HomeworkSessionStatus Status { get; set; }
    public DateTime StartedUtc { get; set; }
    public DateTime? EndedUtc { get; set; }
    public int PausedSeconds { get; set; }
    public DateTime? PauseStartedUtc { get; set; }
    public int? ActiveSeconds { get; set; }          // frozen when the session stops
    public int BudgetMinutesSnapshot { get; set; }   // budget at start, so later edits don't rewrite history
    public string? ApprovedBy { get; set; }
    public DateTime? ApprovedUtc { get; set; }
    public bool AutoClosed { get; set; }
    public bool ParentAdjusted { get; set; }
    public string? Notes { get; set; }
}

public class HomeworkSettings
{
    public int Id { get; set; } = 1;                // single row
    public int RolloverHourLocal { get; set; } = 4;
    public string TimeZoneId { get; set; } = "America/Chicago";
    public int DoubleTapCooldownSeconds { get; set; } = 10;
    public int MinSessionMinutes { get; set; } = 2;
    public int MaxSessionMinutes { get; set; } = 180;
    public string? AutoCloseTimeLocal { get; set; } = "21:00"; // 9:00 PM Central
}
```


### DbContext and schema

```csharp
// FamilyDashboard.Api/Data/ApplicationDbContext.cs  (additions)
public DbSet<HomeworkChild> HomeworkChildren => Set<HomeworkChild>();
public DbSet<NfcTag> NfcTags => Set<NfcTag>();
public DbSet<HomeworkSession> HomeworkSessions => Set<HomeworkSession>();
public DbSet<HomeworkSettings> HomeworkSettings => Set<HomeworkSettings>();

// inside OnModelCreating, after the CalendarPreferences block:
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
```

> **No migration command.** The repo doesn't use EF migrations, so don't run `dotnet ef migrations add`. Add the tables the same way `CalendarPreferences` was added: a `CREATE TABLE IF NOT EXISTS` block in `Program.cs` after `EnsureCreated()`. That works on both a fresh database and the existing Azure one.

```csharp
// FamilyDashboard.Api/Program.cs, right after the existing CalendarPreferences CREATE TABLE IF NOT EXISTS
dbContext.Database.ExecuteSqlRaw(@"
    CREATE TABLE IF NOT EXISTS HomeworkChildren (
        Id INTEGER NOT NULL CONSTRAINT PK_HomeworkChildren PRIMARY KEY AUTOINCREMENT,
        Name TEXT NOT NULL,
        Color TEXT NOT NULL,
        Avatar TEXT NULL,
        DailyBudgetMinutes INTEGER NOT NULL,
        SortOrder INTEGER NOT NULL,
        IsActive INTEGER NOT NULL,
        IsDraft INTEGER NOT NULL,
        DeletedUtc TEXT NULL
    );
    CREATE TABLE IF NOT EXISTS NfcTags (
        Id INTEGER NOT NULL CONSTRAINT PK_NfcTags PRIMARY KEY AUTOINCREMENT,
        Uid TEXT NOT NULL,
        ChildId INTEGER NULL,
        Role INTEGER NOT NULL,
        Label TEXT NULL,
        IsActive INTEGER NOT NULL,
        LastTapUtc TEXT NULL,
        CONSTRAINT FK_NfcTags_HomeworkChildren_ChildId FOREIGN KEY (ChildId)
            REFERENCES HomeworkChildren (Id) ON DELETE SET NULL
    );
    CREATE UNIQUE INDEX IF NOT EXISTS IX_NfcTags_Uid ON NfcTags (Uid);
    CREATE TABLE IF NOT EXISTS HomeworkSessions (
        Id INTEGER NOT NULL CONSTRAINT PK_HomeworkSessions PRIMARY KEY AUTOINCREMENT,
        ChildId INTEGER NOT NULL,
        LocalDate TEXT NOT NULL,
        Status INTEGER NOT NULL,
        StartedUtc TEXT NOT NULL,
        EndedUtc TEXT NULL,
        PausedSeconds INTEGER NOT NULL,
        PauseStartedUtc TEXT NULL,
        ActiveSeconds INTEGER NULL,
        BudgetMinutesSnapshot INTEGER NOT NULL,
        ApprovedBy TEXT NULL,
        ApprovedUtc TEXT NULL,
        AutoClosed INTEGER NOT NULL,
        ParentAdjusted INTEGER NOT NULL,
        Notes TEXT NULL,
        CONSTRAINT FK_HomeworkSessions_HomeworkChildren_ChildId FOREIGN KEY (ChildId)
            REFERENCES HomeworkChildren (Id) ON DELETE CASCADE
    );
    CREATE INDEX IF NOT EXISTS IX_HomeworkSessions_ChildId_LocalDate
        ON HomeworkSessions (ChildId, LocalDate);
    CREATE TABLE IF NOT EXISTS HomeworkSettings (
        Id INTEGER NOT NULL CONSTRAINT PK_HomeworkSettings PRIMARY KEY,
        RolloverHourLocal INTEGER NOT NULL,
        TimeZoneId TEXT NOT NULL,
        DoubleTapCooldownSeconds INTEGER NOT NULL,
        MinSessionMinutes INTEGER NOT NULL,
        MaxSessionMinutes INTEGER NOT NULL,
        AutoCloseTimeLocal TEXT NULL
    );
    INSERT OR IGNORE INTO HomeworkSettings
        (Id, RolloverHourLocal, TimeZoneId, DoubleTapCooldownSeconds, MinSessionMinutes, MaxSessionMinutes, AutoCloseTimeLocal)
        VALUES (1, 4, 'America/Chicago', 10, 2, 180, '21:00');
");
```

If you'd rather move to real migrations later, that's a separate change: you'd baseline the existing database first.


### Clock and homework day

```csharp
// FamilyDashboard.Api/Services/HomeworkClock.cs
namespace FamilyDashboard.Api.Services;

public interface IHomeworkClock { DateTime UtcNow { get; } }
public sealed class SystemHomeworkClock : IHomeworkClock { public DateTime UtcNow => DateTime.UtcNow; }

public static class HomeworkDay
{
    public static TimeZoneInfo Zone(string id)
    {
        try { return TimeZoneInfo.FindSystemTimeZoneById(id); }
        catch (TimeZoneNotFoundException)
        {
            // Windows without ICU knows the zone by its Windows name.
            return TimeZoneInfo.FindSystemTimeZoneById("Central Standard Time");
        }
    }

    /// <summary>The homework day for a UTC instant: local time shifted back by the rollover hour.</summary>
    public static DateOnly For(DateTime utc, TimeZoneInfo zone, int rolloverHour)
    {
        var local = TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), zone);
        return DateOnly.FromDateTime(local.AddHours(-rolloverHour));
    }

    public static DateTime ToLocal(DateTime utc, TimeZoneInfo zone) =>
        TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), zone);
}
```

The clock interface lets tests control time. The homework day is the Central date after subtracting 4 hours, so 3:30 AM still counts as the previous day.


### Tap state machine: FamilyDashboard.Api/Services/HomeworkService.cs

- Registration window open: the tap is consumed for card registration or card testing, before any normal timer logic runs.
- Same card within 10 s: ignored (cooldown), using NfcTag.LastTapUtc.
- Stop less than 2 min after start: ignored, so an accidental double-tap can't end a session.
- Child tap while paused: ignored. Only a signed-in parent resumes.
- Child tap while pending approval: ignored.
- Auto-close runs before each tap and each today request: at 9:00 PM Central, past MaxSessionMinutes, or left open from an earlier homework day. A session closed by the evening cutoff ends at 9:00 PM Central, even if the dashboard checks later. A session started after 9:00 PM Central still closes at MaxSessionMinutes or the 4:00 AM Central rollover. Auto-closed sessions go to PendingApproval with AutoClosed set.
- Several approved sessions in one day are added together in seconds. Drop the partial minute from that daily total before calculating earned time. The stored ActiveSeconds keeps the exact duration, and the 2-minute minimum session still uses actual active time.

```csharp
// FamilyDashboard.Api/Services/HomeworkService.cs
using FamilyDashboard.Api.Data;
using FamilyDashboard.Api.Entities;
using Microsoft.EntityFrameworkCore;

namespace FamilyDashboard.Api.Services;

public enum TapOutcome
{
    Started, Stopped, IgnoredCooldown, IgnoredTooShort, IgnoredPaused,
    IgnoredPendingApproval, UnknownTag, ParentTag,
    CaptureRegistered, CaptureRejected, CaptureVerified, CaptureExpired
}

public sealed record TapResult(TapOutcome Outcome, string Message, int? ChildId = null, string? ChildName = null);

public interface IHomeworkService
{
    Task<TapResult> TapAsync(string uid, CancellationToken ct = default);
    Task<TapResult> SimulateTapAsync(int childId, CancellationToken ct = default);
    Task<TapResult> SimulateCardAsync(string uid, CancellationToken ct = default);
    Task<HomeworkTodayDto> GetTodayAsync(CancellationToken ct = default);
    Task<bool> PauseAsync(int childId, CancellationToken ct = default);
    Task<bool> ResumeAsync(int childId, CancellationToken ct = default);
    Task<bool> ApproveAsync(int sessionId, string parent, int? activeMinutesOverride, CancellationToken ct = default);
    Task<bool> RejectAsync(int sessionId, string parent, CancellationToken ct = default);
    Task<bool> SetTagActiveAsync(int tagId, bool active, CancellationToken ct = default);
}

public sealed partial class HomeworkService(
    ApplicationDbContext db, IHomeworkClock clock, NfcEnrollmentState enrollment) : IHomeworkService
{
    private static readonly HomeworkSessionStatus[] Open =
        [HomeworkSessionStatus.Running, HomeworkSessionStatus.Paused, HomeworkSessionStatus.PendingApproval];

    public static string NormalizeUid(string uid) =>
        new(uid.Where(char.IsLetterOrDigit).Select(char.ToUpperInvariant).ToArray());

    // ---------- taps ----------

    public async Task<TapResult> TapAsync(string uid, CancellationToken ct = default)
    {
        await enrollment.Gate.WaitAsync(ct);
        try { return await TapCoreAsync(uid, ct); }
        finally { enrollment.Gate.Release(); }
    }

    private async Task<TapResult> TapCoreAsync(string uid, CancellationToken ct)
    {
        var normalized = NormalizeUid(uid);
        var captured = await TryCaptureAsync(normalized, ct);
        if (captured is not null) return captured;

        var tag = await db.NfcTags.Include(t => t.Child)
            .SingleOrDefaultAsync(t => t.Uid == normalized && t.IsActive, ct);

        if (tag is null || tag.Child is { IsActive: false })
            return new TapResult(TapOutcome.UnknownTag, "Unknown card");
        if (tag.Role == NfcTagRole.Parent || tag.Child is null)
            return new TapResult(TapOutcome.ParentTag, "Parent card: use the parent controls");

        var now = clock.UtcNow;
        var settings = await SettingsAsync(ct);

        if (tag.LastTapUtc is { } last &&
            (now - last.UtcDateTime).TotalSeconds < settings.DoubleTapCooldownSeconds)
            return new TapResult(TapOutcome.IgnoredCooldown, $"{tag.Child.Name}: already tapped", tag.ChildId, tag.Child.Name);

        tag.LastTapUtc = now;
        var result = await ApplyChildTapAsync(tag.Child, now, settings, ct);
        await db.SaveChangesAsync(ct);
        return result;
    }

    /// <summary>Phase 1 "Simulate tap" button: same rules, no cooldown (the button is deliberate).</summary>
    public async Task<TapResult> SimulateTapAsync(int childId, CancellationToken ct = default)
    {
        await enrollment.Gate.WaitAsync(ct);
        try
        {
            RefreshEnrollmentExpiry();
            if (enrollment.Current is not null && enrollment.Current.Stage != EnrollmentStage.Verified)
            {
                var active = await db.NfcTags.AsNoTracking()
                    .FirstOrDefaultAsync(t => t.ChildId == childId && t.IsActive, ct);
                if (active is not null)
                    return (await TryCaptureAsync(active.Uid, ct))!;
                return new TapResult(TapOutcome.CaptureRejected, "Use Simulate new card in the registration wizard");
            }

            var child = await db.HomeworkChildren.SingleOrDefaultAsync(c => c.Id == childId && c.IsActive, ct);
            if (child is null) return new TapResult(TapOutcome.UnknownTag, "Unknown child");
            if (enrollment.Current is not null)
                return new TapResult(TapOutcome.CaptureRejected, "Finish or cancel card registration first");

            var result = await ApplyChildTapAsync(child, clock.UtcNow, await SettingsAsync(ct), ct);
            await db.SaveChangesAsync(ct);
            return result;
        }
        finally { enrollment.Gate.Release(); }
    }

    /// <summary>Phase 1 simulated card UID. Goes through exactly the same pipeline as a reader tap.</summary>
    public Task<TapResult> SimulateCardAsync(string uid, CancellationToken ct = default) => TapAsync(uid, ct);

    private async Task<TapResult> ApplyChildTapAsync(HomeworkChild child, DateTime now, HomeworkSettings s, CancellationToken ct)
    {
        await AutoCloseStaleAsync(now, s, ct);
        var today = DayKey(now, s);

        var session = await db.HomeworkSessions
            .Where(x => x.ChildId == child.Id && x.LocalDate == today && Open.Contains(x.Status))
            .OrderByDescending(x => x.StartedUtc)
            .FirstOrDefaultAsync(ct);

        if (session is null)
        {
            db.HomeworkSessions.Add(new HomeworkSession
            {
                ChildId = child.Id,
                LocalDate = today,
                Status = HomeworkSessionStatus.Running,
                StartedUtc = now,
                BudgetMinutesSnapshot = child.DailyBudgetMinutes
            });
            return new TapResult(TapOutcome.Started, $"{child.Name} started homework", child.Id, child.Name);
        }

        switch (session.Status)
        {
            case HomeworkSessionStatus.Paused:
                return new TapResult(TapOutcome.IgnoredPaused, $"{child.Name} is paused; a parent resumes", child.Id, child.Name);

            case HomeworkSessionStatus.PendingApproval:
                return new TapResult(TapOutcome.IgnoredPendingApproval, $"{child.Name}: waiting for a parent", child.Id, child.Name);

            default:
                var active = ActiveSeconds(session, now);
                if (active < s.MinSessionMinutes * 60)
                    return new TapResult(TapOutcome.IgnoredTooShort, $"{child.Name}: tap again in a moment to stop", child.Id, child.Name);

                session.Status = HomeworkSessionStatus.PendingApproval;
                session.EndedUtc = now;
                session.ActiveSeconds = active;
                return new TapResult(TapOutcome.Stopped, $"{child.Name} finished; waiting for a parent", child.Id, child.Name);
        }
    }

    // ---------- parent actions (controller requires sign-in) ----------

    public async Task<bool> PauseAsync(int childId, CancellationToken ct = default)
    {
        var s = await SettingsAsync(ct);
        var session = await OpenSessionAsync(childId, DayKey(clock.UtcNow, s), ct);
        if (session is not { Status: HomeworkSessionStatus.Running }) return false;
        session.Status = HomeworkSessionStatus.Paused;
        session.PauseStartedUtc = clock.UtcNow;
        await db.SaveChangesAsync(ct);
        return true;
    }

    public async Task<bool> ResumeAsync(int childId, CancellationToken ct = default)
    {
        var s = await SettingsAsync(ct);
        var session = await OpenSessionAsync(childId, DayKey(clock.UtcNow, s), ct);
        if (session is not { Status: HomeworkSessionStatus.Paused }) return false;
        session.PausedSeconds += (int)(clock.UtcNow - session.PauseStartedUtc!.Value).TotalSeconds;
        session.PauseStartedUtc = null;
        session.Status = HomeworkSessionStatus.Running;
        await db.SaveChangesAsync(ct);
        return true;
    }

    public async Task<bool> ApproveAsync(int sessionId, string parent, int? activeMinutesOverride, CancellationToken ct = default)
    {
        var session = await db.HomeworkSessions.FindAsync([sessionId], ct);
        if (session is not { Status: HomeworkSessionStatus.PendingApproval }) return false;
        if (activeMinutesOverride is { } m) { session.ActiveSeconds = Math.Max(0, m) * 60; session.ParentAdjusted = true; }
        session.Status = HomeworkSessionStatus.Approved;
        session.ApprovedBy = parent;
        session.ApprovedUtc = clock.UtcNow;
        await db.SaveChangesAsync(ct);
        return true;
    }

    public async Task<bool> RejectAsync(int sessionId, string parent, CancellationToken ct = default)
    {
        var session = await db.HomeworkSessions.FindAsync([sessionId], ct);
        if (session is not { Status: HomeworkSessionStatus.PendingApproval }) return false;
        session.Status = HomeworkSessionStatus.Rejected;
        session.ApprovedBy = parent;
        session.ApprovedUtc = clock.UtcNow;
        await db.SaveChangesAsync(ct);
        return true;
    }

    public async Task<bool> SetTagActiveAsync(int tagId, bool active, CancellationToken ct = default)
    {
        var tag = await db.NfcTags.FindAsync([tagId], ct);
        if (tag is null) return false;
        if (active && !tag.IsActive) return false;   // retired cards stay retired; register a new card instead
        tag.IsActive = active;
        await db.SaveChangesAsync(ct);
        return true;
    }

    // ---------- today view + reward math ----------

    public async Task<HomeworkTodayDto> GetTodayAsync(CancellationToken ct = default)
    {
        var now = clock.UtcNow;
        var s = await SettingsAsync(ct);
        if (await AutoCloseStaleAsync(now, s, ct)) await db.SaveChangesAsync(ct);
        var today = DayKey(now, s);

        var children = await db.HomeworkChildren.Where(c => c.IsActive)
            .OrderBy(c => c.SortOrder).ThenBy(c => c.Name).ToListAsync(ct);
        var sessions = await db.HomeworkSessions.Where(x => x.LocalDate == today).ToListAsync(ct);

        var rows = children.Select(c =>
        {
            var mine = sessions.Where(x => x.ChildId == c.Id).ToList();
            var open = mine.Where(x => Open.Contains(x.Status)).OrderByDescending(x => x.StartedUtc).FirstOrDefault();
            var approvedSeconds = mine.Where(x => x.Status == HomeworkSessionStatus.Approved).Sum(x => x.ActiveSeconds ?? 0);
            var liveSeconds = open is null ? 0 : ActiveSeconds(open, now);
            return new HomeworkChildTodayDto(
                c.Id, c.Name, c.Color, c.DailyBudgetMinutes,
                open?.Status.ToString() ?? (mine.Any(x => x.Status == HomeworkSessionStatus.Approved) ? "Done" : "NotStarted"),
                open?.Id,
                liveSeconds,
                approvedSeconds,
                EarnedMinutes(c.DailyBudgetMinutes, approvedSeconds),
                mine.Where(x => x.Status == HomeworkSessionStatus.PendingApproval).Select(x => x.Id).ToList(),
                c.Avatar);
        }).ToList();

        return new HomeworkTodayDto(today, rows);
    }

    /// <summary>Whole homework minutes; a partial minute is dropped (12 min 59 s counts as 12).</summary>
    public static int CountedHomeworkMinutes(int approvedActiveSeconds) =>
        Math.Max(0, approvedActiveSeconds) / 60;

    /// <summary>Earned screen/Wii minutes = budget - whole approved homework minutes, never below 0.</summary>
    public static int EarnedMinutes(int budgetMinutes, int approvedActiveSeconds) =>
        Math.Max(0, budgetMinutes - CountedHomeworkMinutes(approvedActiveSeconds));

    // ---------- helpers ----------

    public static int ActiveSeconds(HomeworkSession x, DateTime now)
    {
        if (x.ActiveSeconds is { } frozen && x.Status is not (HomeworkSessionStatus.Running or HomeworkSessionStatus.Paused))
            return frozen;
        var end = x.Status == HomeworkSessionStatus.Paused ? x.PauseStartedUtc!.Value : (x.EndedUtc ?? now);
        return Math.Max(0, (int)(end - x.StartedUtc).TotalSeconds - x.PausedSeconds);
    }

    private async Task<bool> AutoCloseStaleAsync(DateTime now, HomeworkSettings s, CancellationToken ct)
    {
        var today = DayKey(now, s);
        var zone = HomeworkDay.Zone(s.TimeZoneId);
        TimeOnly? cutoff = TimeOnly.TryParse(s.AutoCloseTimeLocal, out var t) ? t : null;

        var open = await db.HomeworkSessions
            .Where(x => x.Status == HomeworkSessionStatus.Running || x.Status == HomeworkSessionStatus.Paused)
            .ToListAsync(ct);

        var changed = false;
        foreach (var x in open)
        {
            var active = ActiveSeconds(x, now);
            var pastDay = string.CompareOrdinal(x.LocalDate, today) < 0;
            var pastMax = active >= s.MaxSessionMinutes * 60;

            DateTime? cutoffUtc = null;
            if (cutoff is { } c)
            {
                // 9:00 PM Central on the session's homework day, which remains valid after midnight.
                var day = DateOnly.ParseExact(x.LocalDate, "yyyy-MM-dd");
                cutoffUtc = TimeZoneInfo.ConvertTimeToUtc(
                    DateTime.SpecifyKind(day.ToDateTime(c), DateTimeKind.Unspecified), zone);
            }
            var pastCutoff = cutoffUtc is { } cut && now >= cut &&
                             DateTime.SpecifyKind(x.StartedUtc, DateTimeKind.Utc) < cut;
            if (!pastDay && !pastMax && !pastCutoff) continue;

            var endAt = pastCutoff ? cutoffUtc!.Value : now;
            if (x.Status == HomeworkSessionStatus.Paused)
            {
                var pauseStart = x.PauseStartedUtc!.Value;
                if (pauseStart < endAt)
                    x.PausedSeconds += (int)(endAt - pauseStart).TotalSeconds;
                x.PauseStartedUtc = null;
            }
            x.EndedUtc = endAt;
            x.ActiveSeconds = Math.Max(0, (int)(endAt - x.StartedUtc).TotalSeconds - x.PausedSeconds);
            x.Status = HomeworkSessionStatus.PendingApproval;
            x.AutoClosed = true;
            changed = true;
        }
        return changed;
    }

    private async Task<HomeworkSession?> OpenSessionAsync(int childId, string day, CancellationToken ct) =>
        await db.HomeworkSessions
            .Where(x => x.ChildId == childId && x.LocalDate == day && Open.Contains(x.Status))
            .OrderByDescending(x => x.StartedUtc).FirstOrDefaultAsync(ct);

    private async Task<HomeworkSettings> SettingsAsync(CancellationToken ct) =>
        await db.HomeworkSettings.AsNoTracking().SingleOrDefaultAsync(x => x.Id == 1, ct) ?? new HomeworkSettings();

    private static string DayKey(DateTime utc, HomeworkSettings s) =>
        HomeworkDay.For(utc, HomeworkDay.Zone(s.TimeZoneId), s.RolloverHourLocal).ToString("yyyy-MM-dd");
}

public sealed record HomeworkTodayDto(string LocalDate, List<HomeworkChildTodayDto> Children);
public sealed record HomeworkChildTodayDto(
    int ChildId, string Name, string Color, int BudgetMinutes, string Status, int? OpenSessionId,
    int LiveSeconds, int ApprovedSeconds, int EarnedMinutes, List<int> PendingSessionIds, string? Avatar = null);
```


### Endpoints: FamilyDashboard.Api/Controllers/HomeworkController.cs

| Endpoint | Who | Purpose |
| --- | --- | --- |
| `POST /api/homework/tap` | Kiosk | Reader tap with `{ uid }` |
| `POST /api/homework/simulate-tap` | Kiosk | Phase 1 Simulate tap button with `{ childId }`, or the wizard's simulated card with `{ uid }` |
| `GET /api/homework/today` | Anyone viewing | Per-child status, live time, earned time, pending sessions |
| `POST /api/homework/children/{id}/pause` | Parent | Pause a running session |
| `POST /api/homework/children/{id}/resume` | Parent | Resume a paused session |
| `POST /api/homework/sessions/{id}/approve` | Parent | Approve, optionally overriding minutes |
| `POST /api/homework/sessions/{id}/reject` | Parent | Reject a pending session |
| `POST /api/homework/tags/{id}/deactivate` | Parent | Retire a lost card immediately; reactivating a retired card is not allowed |

```csharp
// FamilyDashboard.Api/Controllers/HomeworkController.cs
using FamilyDashboard.Api.Entities;
using FamilyDashboard.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace FamilyDashboard.Api.Controllers;

public sealed record TapRequest(string Uid);
public sealed record SimulateTapRequest(int? ChildId = null, string? Uid = null);
public sealed record ApproveRequest(int? ActiveMinutesOverride);

[ApiController]
[Route("api/homework")]
public class HomeworkController(IHomeworkService homework) : ControllerBase
{
    // Kiosk endpoints: anonymous, like /api/calendar/preferences.
    [HttpPost("tap")]
    public async Task<ActionResult<TapResult>> Tap([FromBody] TapRequest request, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.Uid)) return BadRequest("Uid is required.");
        return Ok(await homework.TapAsync(request.Uid, ct));
    }

    [HttpPost("simulate-tap")]
    public async Task<ActionResult<TapResult>> SimulateTap([FromBody] SimulateTapRequest request, CancellationToken ct)
    {
        if (!string.IsNullOrWhiteSpace(request.Uid))
        {
            if (User.Identity?.IsAuthenticated != true) return Unauthorized();
            return Ok(await homework.SimulateCardAsync(request.Uid, ct));
        }
        if (request.ChildId is not { } childId) return BadRequest("ChildId or Uid is required.");
        return Ok(await homework.SimulateTapAsync(childId, ct));
    }

    [HttpGet("today")]
    public async Task<ActionResult<HomeworkTodayDto>> Today(CancellationToken ct) =>
        Ok(await homework.GetTodayAsync(ct));

    // Parent-only endpoints: ASP.NET Identity cookie, same as /api/me/smartthings.
    [Authorize]
    [HttpPost("children/{childId:int}/pause")]
    public async Task<IActionResult> Pause(int childId, CancellationToken ct) =>
        await homework.PauseAsync(childId, ct) ? NoContent() : Conflict("No running session.");

    [Authorize]
    [HttpPost("children/{childId:int}/resume")]
    public async Task<IActionResult> Resume(int childId, CancellationToken ct) =>
        await homework.ResumeAsync(childId, ct) ? NoContent() : Conflict("No paused session.");

    [Authorize]
    [HttpPost("sessions/{sessionId:int}/approve")]
    public async Task<IActionResult> Approve(int sessionId, [FromBody] ApproveRequest? request, CancellationToken ct) =>
        await homework.ApproveAsync(sessionId, User.Identity?.Name ?? "parent", request?.ActiveMinutesOverride, ct)
            ? NoContent() : Conflict("Session is not waiting for approval.");

    [Authorize]
    [HttpPost("sessions/{sessionId:int}/reject")]
    public async Task<IActionResult> Reject(int sessionId, CancellationToken ct) =>
        await homework.RejectAsync(sessionId, User.Identity?.Name ?? "parent", ct)
            ? NoContent() : Conflict("Session is not waiting for approval.");

    [Authorize]
    [HttpPost("tags/{tagId:int}/deactivate")]
    public async Task<IActionResult> DeactivateTag(int tagId, CancellationToken ct) =>
        await homework.SetTagActiveAsync(tagId, false, ct) ? NoContent() : NotFound();
}
```

The Blazor client is served from the same origin as the API, so the Identity cookie goes along with these calls automatically. `simulate-tap` by child is anonymous in Phase 1 so the flow works without cards; in Phase 2, restrict it to signed-in parents. Simulating a specific card UID always requires parent sign-in.


### Program.cs registrations

```csharp
// FamilyDashboard.Api/Program.cs (add with the other service registrations)
builder.Services.AddSingleton<IHomeworkClock, SystemHomeworkClock>();
builder.Services.AddSingleton<NfcEnrollmentState>();
builder.Services.AddScoped<HomeworkService>();
builder.Services.AddScoped<IHomeworkService>(sp => sp.GetRequiredService<HomeworkService>());

// Make [Authorize] API calls return 401/403 instead of redirecting to a login page.
builder.Services.ConfigureApplicationCookie(options =>
{
    options.Cookie.HttpOnly = true;
    options.Cookie.SameSite = SameSiteMode.Strict;
    options.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
    options.SlidingExpiration = true;
    options.Events.OnRedirectToLogin = ctx => { ctx.Response.StatusCode = StatusCodes.Status401Unauthorized; return Task.CompletedTask; };
    options.Events.OnRedirectToAccessDenied = ctx => { ctx.Response.StatusCode = StatusCodes.Status403Forbidden; return Task.CompletedTask; };
});
```


### Homework tab: Index.razor and Modules/Tiles/Homework.razor

```razor
@* FamilyDashboard.Blazor/Pages/Index.razor: add alongside the Smart Home / Weather / Calendar buttons *@
<button class="nav-link dashboard-tab-link @(_activeTab == "homework" ? "active" : "")"
        @onclick='() => ChangeTab("homework")'
        aria-label="Homework" title="Homework">
    <i class="fa-solid fa-stopwatch" aria-hidden="true"></i>
    <span class="dashboard-tab-label">Homework</span>
</button>

@* ...and in dashboard-tab-content: *@
<div class="tab-pane fade @(_activeTab == "homework" ? "show active" : "")">
    @if (_activeTab == "homework") { <Homework /> }
</div>

@* Update IsTabAvailable ("homework" => true) and, if wanted, GetDefaultTab. *@
```

```razor
@* FamilyDashboard.Blazor/Modules/Tiles/Homework.razor (outline) *@
@inject HttpClient Http
@inject IJSRuntime JsRuntime
@implements IAsyncDisposable

<div class="d-flex flex-wrap gap-2">
    @foreach (var c in _today?.Children ?? [])
    {
        <div class="border m-1 p-2" style="min-width: 180px; border-color: @c.Color">
            <strong>@if (c.Avatar is not null) { <i class="fa-solid @c.Avatar me-1" aria-hidden="true"></i> }@c.Name</strong>
            <div>@StatusLabel(c.Status)</div>
            <div>@Format(c.LiveSeconds) of @c.BudgetMinutes min</div>
            <div>Earned tonight: @c.EarnedMinutes min</div>
            <button class="btn btn-sm btn-outline-secondary" @onclick="() => SimulateTapAsync(c.ChildId)">Simulate tap</button>
            @if (_isParent)
            {
                @if (c.Status == "Running") { <button class="btn btn-sm" @onclick="() => ParentPostAsync($"api/homework/children/{c.ChildId}/pause")">Pause</button> }
                @if (c.Status == "Paused")  { <button class="btn btn-sm" @onclick="() => ParentPostAsync($"api/homework/children/{c.ChildId}/resume")">Resume</button> }
                @foreach (var id in c.PendingSessionIds)
                {
                    <button class="btn btn-sm btn-success" @onclick="() => ParentPostAsync($"api/homework/sessions/{id}/approve")">Approve</button>
                    <button class="btn btn-sm btn-danger"  @onclick="() => ParentPostAsync($"api/homework/sessions/{id}/reject")">Reject</button>
                }
            }
        </div>
    }
</div>
@if (_toast is not null) { <div class="alert alert-info mt-2">@_toast</div> }
@if (_isParent && !_managing) { <button class="btn btn-link" @onclick="() => _managing = true">Manage children</button> }
@if (_isParent && _managing)
{
    <HomeworkChildren @ref="_manager" OnChanged="RefreshAsync" OnClose="CloseManagerAsync" />
}
@if (!_isParent) { <button class="btn btn-link" @onclick="() => _showParentLogin = true">Parent sign-in</button> }
@* Parent sign-in reuses the Smart Home pattern: POST api/auth/login, then GET api/auth/status. *@

@code {
    private HomeworkTodayDto? _today;
    private string? _toast;
    private bool _isParent, _showParentLogin, _managing;
    private HomeworkChildren? _manager;

    private async Task CloseManagerAsync()
    {
        _managing = false;
        await RefreshAsync();
    }
    private DotNetObjectReference<Homework>? _self;
    private PeriodicTimer? _poll;

    protected override async Task OnInitializedAsync()
    {
        _self = DotNetObjectReference.Create(this);
        await JsRuntime.InvokeVoidAsync("familyDashboard.setNfcCallback", _self);
        await RefreshAsync();
        _ = PollAsync();
    }

    [JSInvokable]
    public async Task OnNfcScan(string uid)
    {
        var result = await Http.PostAsJsonAsync("api/homework/tap", new { Uid = uid });
        _toast = (await result.Content.ReadFromJsonAsync<TapResultDto>())?.Message;
        if (_manager is not null) await _manager.RefreshRegistrationAsync();
        await RefreshAsync();
    }

    private async Task SimulateTapAsync(int childId)
    {
        var result = await Http.PostAsJsonAsync("api/homework/simulate-tap", new { ChildId = childId });
        _toast = (await result.Content.ReadFromJsonAsync<TapResultDto>())?.Message;
        await RefreshAsync();
    }

    private async Task ParentPostAsync(string url)
    {
        await Http.PostAsJsonAsync(url, new { });
        await RefreshAsync();
    }

    private async Task RefreshAsync()
    {
        _today = await Http.GetFromJsonAsync<HomeworkTodayDto>("api/homework/today");
        var status = await Http.GetFromJsonAsync<AuthStatusDto>("api/auth/status");
        _isParent = status?.IsAuthenticated == true;
        StateHasChanged();
    }

    private async Task PollAsync()
    {
        _poll = new PeriodicTimer(TimeSpan.FromSeconds(5));
        while (await _poll.WaitForNextTickAsync())
            await InvokeAsync(RefreshAsync);
    }

    public async ValueTask DisposeAsync()
    {
        _poll?.Dispose();
        try { await JsRuntime.InvokeVoidAsync("familyDashboard.clearNfcCallback"); } catch { }
        _self?.Dispose();
    }
}
```

Poll every 5 s so the live timers and approvals from a parent's phone show up on the wall display. Keep the cards in the existing bordered-tile style used by `SmartHomeTile.razor`.


### Child onboarding and management

Put this in the Homework tab, behind the parent sign-in already planned there. The Homework tab owns the NFC listener, and Smart Home sets the precedent of keeping feature-specific admin next to the feature. The Settings modal in `MainLayout.razor` only stores display preferences in browser local storage.

1. **Enter the child's name.** Name is required. Color and avatar are optional; no color means the default blue.
2. **Set the daily budget.** Minutes per day, default 60. Pressing Next creates a hidden draft child, which appears on the dashboard only after saving.
3. **Tap the new card now.** The server opens a 30-second capture window. The next reader tap becomes this child's card. The wizard's Simulate new card button sends a generated UID through the same tap pipeline.
4. **Test the card.** Tap the same card again within another 30 seconds, or press Simulate test tap. No timer starts during either step.
5. **Confirm and save.** Save stores the card and activates the child together. Cancel discards a new draft.

| Endpoint | Who | Purpose |
| --- | --- | --- |
| `GET /api/homework/children` | Parent | List children, including unfinished drafts, with their cards |
| `POST /api/homework/children` | Parent | Create a draft child: name, optional color and avatar, daily budget |
| `PUT /api/homework/children/{id}` | Parent | Edit name, color, avatar and daily budget |
| `POST /api/homework/children/{id}/register-tag` | Parent | Start a 30-second capture; with `{ replaceTagId }`, first deactivate the lost card |
| `GET /api/homework/children/{id}/register-tag` | Parent | Read capture status for the wizard |
| `POST /api/homework/children/{id}/register-tag/test` | Parent | Restart the 30-second test window for the captured card |
| `POST /api/homework/children/{id}/register-tag/save` | Parent | Save the tested card and activate the child |
| `DELETE /api/homework/children/{id}/register-tag` | Parent | Cancel capture and discard a new draft |
| `DELETE /api/homework/children/{id}` | Parent | Remove the child softly and keep history |

- Duplicate cards: reject any card already in `NfcTags`, including retired cards and parent cards. Show why and keep listening until the window ends.
- During capture, every real or simulated tap is consumed before the normal tap logic. This is a single household with one wall reader, so there is one capture window at a time.
- The capture window is held in memory on the server. An app restart clears it; the unfinished draft remains in Manage children so the parent can register a card or remove it.
- Edit: change the child's details without re-registering the card. A new budget applies to today's and future rewards; past sessions keep their `BudgetMinutesSnapshot`.
- Replace a lost card: after confirmation, deactivate the old card immediately, then run the same capture, test and save steps. If the parent cancels, the old card stays deactivated and the child shows Register card.
- Remove: set `IsActive = false` and `DeletedUtc`, deactivate the child's cards, and cancel any unfinished sessions. Keep the child row and all sessions. Don't hard-delete, because the session foreign key cascades.
- Parent-only homework endpoints require ASP.NET Identity sign-in, the same cookie used by `/api/me/smartthings`. `/api/auth/register` currently lets anyone create an account, so close self-registration after the parent accounts exist. Until that happens, treat every signed-in Identity user as a parent.

Capture state: `FamilyDashboard.Api/Services/NfcEnrollmentState.cs`

```csharp
// FamilyDashboard.Api/Services/NfcEnrollmentState.cs
namespace FamilyDashboard.Api.Services;

public enum EnrollmentStage { Waiting, Verifying, Verified, Expired }

public sealed class PendingEnrollment
{
    public int ChildId { get; init; }
    public string ParentId { get; init; } = "";
    public EnrollmentStage Stage { get; set; } = EnrollmentStage.Waiting;
    public DateTime ExpiresUtc { get; set; }
    public string? Uid { get; set; }
    public string? Error { get; set; }
}

// One wall reader, one household: a single capture window for this App Service instance.
public sealed class NfcEnrollmentState
{
    public SemaphoreSlim Gate { get; } = new(1, 1);
    public PendingEnrollment? Current { get; set; }
}

public sealed record ChildInput(string Name, string? Color, string? Avatar, int DailyBudgetMinutes);
public sealed record ChildResult(bool Ok, string? Error = null, int? ChildId = null);
public sealed record TagDto(int Id, string Uid, bool IsActive, string? Label);
public sealed record ChildAdminDto(
    int Id, string Name, string Color, string? Avatar, int DailyBudgetMinutes, bool IsDraft, List<TagDto> Tags);
public sealed record EnrollmentDto(
    int ChildId, string Stage, DateTime ExpiresUtc, string? Uid, string? Error);
```

Service: `FamilyDashboard.Api/Services/HomeworkService.Children.cs`

```csharp
// FamilyDashboard.Api/Services/HomeworkService.Children.cs
using System.Text.RegularExpressions;
using FamilyDashboard.Api.Entities;
using Microsoft.EntityFrameworkCore;

namespace FamilyDashboard.Api.Services;

public sealed partial class HomeworkService
{
    private static readonly TimeSpan CaptureWindow = TimeSpan.FromSeconds(30);

    private async Task<T> Locked<T>(Func<Task<T>> action, CancellationToken ct)
    {
        await enrollment.Gate.WaitAsync(ct);
        try { return await action(); }
        finally { enrollment.Gate.Release(); }
    }

    // ---- list, create, edit ----

    public Task<List<ChildAdminDto>> ListChildrenAsync(CancellationToken ct = default) => Locked(async () =>
    {
        var children = await db.HomeworkChildren.AsNoTracking().Include(c => c.Tags)
            .Where(c => c.DeletedUtc == null)
            .OrderBy(c => c.SortOrder).ThenBy(c => c.Name).ToListAsync(ct);
        return children.Select(c => new ChildAdminDto(
            c.Id, c.Name, c.Color, c.Avatar, c.DailyBudgetMinutes, c.IsDraft,
            c.Tags.OrderByDescending(t => t.IsActive).ThenBy(t => t.Id)
                .Select(t => new TagDto(t.Id, t.Uid, t.IsActive, t.Label)).ToList())).ToList();
    }, ct);

    public Task<ChildResult> CreateChildAsync(ChildInput input, CancellationToken ct = default) => Locked(async () =>
    {
        if (Validate(input) is { } error) return new ChildResult(false, error);
        var child = new HomeworkChild { IsActive = false, IsDraft = true };
        Apply(child, input);
        db.HomeworkChildren.Add(child);
        await db.SaveChangesAsync(ct);
        return new ChildResult(true, ChildId: child.Id);
    }, ct);

    public Task<ChildResult> UpdateChildAsync(int id, ChildInput input, CancellationToken ct = default) => Locked(async () =>
    {
        if (Validate(input) is { } error) return new ChildResult(false, error);
        var child = await ManagedChildAsync(id, ct);
        if (child is null) return new ChildResult(false, "Child not found.");
        Apply(child, input);
        await db.SaveChangesAsync(ct);
        return new ChildResult(true, ChildId: child.Id);
    }, ct);

    // ---- card registration and replacement ----

    public Task<ChildResult> StartRegistrationAsync(
        int id, string parentId, int? replaceTagId, CancellationToken ct = default) => Locked(async () =>
    {
        var child = await ManagedChildAsync(id, ct);
        if (child is null) return new ChildResult(false, "Child not found.");

        RefreshEnrollmentExpiry();
        var current = enrollment.Current;
        if (current is not null && (current.ChildId != id || current.ParentId != parentId))
        {
            if (current.Stage != EnrollmentStage.Expired)
                return new ChildResult(false, "Another card registration is in progress.");
            enrollment.Current = null;
        }

        if (replaceTagId is { } oldId)
        {
            var old = await db.NfcTags.SingleOrDefaultAsync(
                t => t.Id == oldId && t.ChildId == id && t.IsActive, ct);
            if (old is null) return new ChildResult(false, "Active card not found for this child.");
            old.IsActive = false;                 // lost card stops working immediately
            await db.SaveChangesAsync(ct);
        }

        enrollment.Current = new PendingEnrollment
        {
            ChildId = id,
            ParentId = parentId,
            ExpiresUtc = clock.UtcNow + CaptureWindow
        };
        return new ChildResult(true, ChildId: id);
    }, ct);

    public Task<EnrollmentDto?> GetRegistrationAsync(int id, string parentId, CancellationToken ct = default) =>
        Locked(() =>
        {
            RefreshEnrollmentExpiry();
            var e = Owned(id, parentId);
            return Task.FromResult(e is null ? null :
                new EnrollmentDto(e.ChildId, e.Stage.ToString(), e.ExpiresUtc, e.Uid, e.Error));
        }, ct);

    public Task<ChildResult> RetryTestAsync(int id, string parentId, CancellationToken ct = default) => Locked(() =>
    {
        var e = Owned(id, parentId);
        if (e?.Uid is null) return Task.FromResult(new ChildResult(false, "Tap a new card first."));
        e.Stage = EnrollmentStage.Verifying;
        e.ExpiresUtc = clock.UtcNow + CaptureWindow;
        e.Error = null;
        return Task.FromResult(new ChildResult(true, ChildId: id));
    }, ct);

    public Task<ChildResult> SaveRegistrationAsync(int id, string parentId, CancellationToken ct = default) =>
        Locked(async () =>
        {
            var e = Owned(id, parentId);
            if (e is not { Stage: EnrollmentStage.Verified, Uid: not null })
                return new ChildResult(false, "Test the card before saving.");
            var child = await ManagedChildAsync(id, ct);
            if (child is null) return new ChildResult(false, "Child not found.");
            if (await db.NfcTags.AnyAsync(t => t.Uid == e.Uid, ct))
                return new ChildResult(false, "This card is already registered.");

            db.NfcTags.Add(new NfcTag
            {
                Uid = e.Uid,
                ChildId = id,
                Role = NfcTagRole.Child,
                Label = child.Name,
                IsActive = true,
                LastTapUtc = new DateTimeOffset(clock.UtcNow)  // a repeated test tap won't start a timer
            });
            child.IsDraft = false;
            child.IsActive = true;
            try
            {
                await db.SaveChangesAsync(ct);
            }
            catch (DbUpdateException)
            {
                db.ChangeTracker.Clear();
                return new ChildResult(false, "Could not save the card. It may already be registered.");
            }
            enrollment.Current = null;
            return new ChildResult(true, ChildId: id);
        }, ct);

    public Task<ChildResult> CancelRegistrationAsync(int id, string parentId, CancellationToken ct = default) =>
        Locked(async () =>
        {
            var child = await ManagedChildAsync(id, ct);
            if (child is null) return new ChildResult(false, "Child not found.");
            if (Owned(id, parentId) is not null)
                enrollment.Current = null;

            if (child.IsDraft && enrollment.Current?.ChildId != id)
            {
                db.HomeworkChildren.Remove(child);   // draft has never had sessions or cards
                await db.SaveChangesAsync(ct);
            }
            return new ChildResult(true, ChildId: id);
        }, ct);

    // ---- remove a child, keeping history ----

    public Task<ChildResult> RemoveChildAsync(int id, CancellationToken ct = default) => Locked(async () =>
    {
        var child = await db.HomeworkChildren.Include(c => c.Tags)
            .SingleOrDefaultAsync(c => c.Id == id && c.DeletedUtc == null, ct);
        if (child is null) return new ChildResult(false, "Child not found.");

        var now = clock.UtcNow;
        child.IsActive = false;
        child.IsDraft = false;
        child.DeletedUtc = now;
        foreach (var tag in child.Tags) tag.IsActive = false;

        var open = await db.HomeworkSessions
            .Where(x => x.ChildId == id && Open.Contains(x.Status)).ToListAsync(ct);
        foreach (var s in open)
        {
            if (s.Status is HomeworkSessionStatus.Running or HomeworkSessionStatus.Paused)
            {
                s.ActiveSeconds = ActiveSeconds(s, now);
                s.EndedUtc = now;
                s.PauseStartedUtc = null;
            }
            s.Status = HomeworkSessionStatus.Cancelled;
        }
        await db.SaveChangesAsync(ct);
        if (enrollment.Current?.ChildId == id) enrollment.Current = null;
        return new ChildResult(true, ChildId: id);
    }, ct);

    // ---- called by the tap pipeline while holding enrollment.Gate ----

    private async Task<TapResult?> TryCaptureAsync(string uid, CancellationToken ct)
    {
        RefreshEnrollmentExpiry();
        var e = enrollment.Current;
        if (e is null) return null;

        switch (e.Stage)
        {
            case EnrollmentStage.Waiting:
                if (uid.Length is < 4 or > 64)
                    return Reject(e, "That card could not be read. Tap the new card again.");
                var existing = await db.NfcTags.AsNoTracking().Include(t => t.Child)
                    .SingleOrDefaultAsync(t => t.Uid == uid, ct);
                if (existing is not null)
                {
                    var owner = existing.Child?.Name ?? "another user";
                    return Reject(e, existing.IsActive
                        ? $"This card is already registered to {owner}. Tap a different card."
                        : "This card was retired. Tap a different card.");
                }
                e.Uid = uid;
                e.Error = null;
                e.Stage = EnrollmentStage.Verifying;
                e.ExpiresUtc = clock.UtcNow + CaptureWindow;
                return new TapResult(TapOutcome.CaptureRegistered, "Card captured. Tap the same card again to test it.", e.ChildId);

            case EnrollmentStage.Verifying:
                if (uid != e.Uid)
                    return Reject(e, "That is a different card. Tap the captured card again.");
                e.Error = null;
                e.Stage = EnrollmentStage.Verified;
                return new TapResult(TapOutcome.CaptureVerified, "Card works. Save to finish.", e.ChildId);

            case EnrollmentStage.Expired:
                // For 30 s after a timeout, swallow late taps. Then normal taps resume,
                // while the wizard keeps the state so the parent can retry.
                return clock.UtcNow < e.ExpiresUtc + CaptureWindow
                    ? new TapResult(TapOutcome.CaptureExpired, "Card registration timed out. Start it again.", e.ChildId)
                    : null;

            default:
                // Verified but not yet saved: still swallow taps so nothing starts a timer.
                return new TapResult(TapOutcome.CaptureVerified, "Card tested. Save or cancel to continue.", e.ChildId);
        }
    }

    private static TapResult Reject(PendingEnrollment e, string message)
    {
        e.Error = message;
        return new TapResult(TapOutcome.CaptureRejected, message, e.ChildId);
    }

    private void RefreshEnrollmentExpiry()
    {
        var e = enrollment.Current;
        if (e is null || e.Stage == EnrollmentStage.Verified) return;
        if (clock.UtcNow >= e.ExpiresUtc)
        {
            e.Stage = EnrollmentStage.Expired;
            e.Error = "Timed out. Try again.";
        }
    }

    private PendingEnrollment? Owned(int id, string parentId) =>
        enrollment.Current is { } e && e.ChildId == id && e.ParentId == parentId ? e : null;

    private Task<HomeworkChild?> ManagedChildAsync(int id, CancellationToken ct) =>
        db.HomeworkChildren.SingleOrDefaultAsync(c => c.Id == id && c.DeletedUtc == null, ct);

    private static string? Validate(ChildInput input)
    {
        if (string.IsNullOrWhiteSpace(input.Name) || input.Name.Trim().Length > 64)
            return "Enter a name of 1 to 64 characters.";
        if (input.DailyBudgetMinutes is < 1 or > 1440)
            return "Daily budget must be between 1 and 1440 minutes.";
        if (!string.IsNullOrWhiteSpace(input.Color) && !Regex.IsMatch(input.Color, "^#[0-9a-fA-F]{6}$"))
            return "Color must be a hex value such as #3788d8.";
        if (!string.IsNullOrWhiteSpace(input.Avatar) && !Regex.IsMatch(input.Avatar, "^fa-[a-z0-9-]{1,32}$"))
            return "Choose one of the listed avatars.";
        return null;
    }

    private static void Apply(HomeworkChild child, ChildInput input)
    {
        child.Name = input.Name.Trim();
        child.Color = string.IsNullOrWhiteSpace(input.Color) ? "#3788d8" : input.Color;
        child.Avatar = string.IsNullOrWhiteSpace(input.Avatar) ? null : input.Avatar;
        child.DailyBudgetMinutes = input.DailyBudgetMinutes;
    }
}
```

Controller: `FamilyDashboard.Api/Controllers/HomeworkChildrenController.cs`

```csharp
// FamilyDashboard.Api/Controllers/HomeworkChildrenController.cs
using System.Security.Claims;
using FamilyDashboard.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace FamilyDashboard.Api.Controllers;

public sealed record StartRegistrationRequest(int? ReplaceTagId = null);

[ApiController]
[Authorize]
[Route("api/homework/children")]
public class HomeworkChildrenController(HomeworkService homework) : ControllerBase
{
    private string ParentId => User.FindFirstValue(ClaimTypes.NameIdentifier)!;

    [HttpGet]
    public async Task<IActionResult> List(CancellationToken ct) =>
        Ok(await homework.ListChildrenAsync(ct));

    [HttpPost]
    public async Task<IActionResult> Create([FromBody] ChildInput input, CancellationToken ct)
    {
        var r = await homework.CreateChildAsync(input, ct);
        return r.Ok ? Ok(r) : BadRequest(r);
    }

    [HttpPut("{id:int}")]
    public async Task<IActionResult> Update(int id, [FromBody] ChildInput input, CancellationToken ct) =>
        Reply(await homework.UpdateChildAsync(id, input, ct));

    // Lost card: send { "replaceTagId": <old tag id> }. The old card is deactivated immediately.
    [HttpPost("{id:int}/register-tag")]
    public async Task<IActionResult> Start(int id, [FromBody] StartRegistrationRequest? request, CancellationToken ct) =>
        Reply(await homework.StartRegistrationAsync(id, ParentId, request?.ReplaceTagId, ct));

    [HttpGet("{id:int}/register-tag")]
    public async Task<IActionResult> Status(int id, CancellationToken ct)
    {
        var status = await homework.GetRegistrationAsync(id, ParentId, ct);
        return status is null ? NotFound() : Ok(status);
    }

    [HttpPost("{id:int}/register-tag/test")]
    public async Task<IActionResult> RetryTest(int id, CancellationToken ct) =>
        Reply(await homework.RetryTestAsync(id, ParentId, ct));

    [HttpPost("{id:int}/register-tag/save")]
    public async Task<IActionResult> Save(int id, CancellationToken ct) =>
        Reply(await homework.SaveRegistrationAsync(id, ParentId, ct));

    [HttpDelete("{id:int}/register-tag")]
    public async Task<IActionResult> Cancel(int id, CancellationToken ct) =>
        Reply(await homework.CancelRegistrationAsync(id, ParentId, ct));

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Remove(int id, CancellationToken ct) =>
        Reply(await homework.RemoveChildAsync(id, ct));

    private IActionResult Reply(ChildResult r) => r.Ok ? Ok(r) : Conflict(r);
}
```

Wizard: `FamilyDashboard.Blazor/Modules/Tiles/HomeworkChildren.razor`. Real reader taps reach `Homework.razor`, post to the normal tap endpoint, and then refresh this wizard.

```razor
@* FamilyDashboard.Blazor/Modules/Tiles/HomeworkChildren.razor (outline) *@
@inject HttpClient Http
@implements IAsyncDisposable

<div class="border m-1 p-3 mt-2">
    @if (_error is not null) { <div class="alert alert-danger">@_error</div> }

    @if (_step == Step.List)
    {
        <h3 class="h5">Manage children</h3>
        <button class="btn btn-primary mb-2" @onclick="NewChild">Add child</button>
        @foreach (var c in _children)
        {
            <div class="border p-2 mb-2">
                <strong>@c.Name</strong> · @c.DailyBudgetMinutes min per day
                @foreach (var t in c.Tags)
                {
                    <span class="ms-2">@t.Uid (@(t.IsActive ? "active" : "retired"))</span>
                }
                @if (!c.IsDraft)
                {
                    <button class="btn btn-sm" @onclick="() => BeginEdit(c)">Edit</button>
                }
                @if (c.Tags.FirstOrDefault(t => t.IsActive) is { } active)
                {
                    <button class="btn btn-sm" @onclick="() => BeginReplace(c, active.Id)">Replace lost card</button>
                }
                else
                {
                    <button class="btn btn-sm" @onclick="() => BeginReplace(c, null)">Register card</button>
                }
                @if (_confirmRemove == c.Id)
                {
                    <span>Remove @c.Name? Homework history will be kept.</span>
                    <button class="btn btn-sm btn-danger" @onclick="() => RemoveAsync(c.Id)">Remove</button>
                    <button class="btn btn-sm" @onclick="() => _confirmRemove = null">Keep</button>
                }
                else
                {
                    <button class="btn btn-sm btn-outline-danger" @onclick="() => _confirmRemove = c.Id">Remove</button>
                }
            </div>
        }
        <button class="btn btn-link" @onclick="OnClose">Done</button>
    }
    else if (_step == Step.Details)
    {
        <h3 class="h5">1. Child</h3>
        <label class="form-label">Name <input class="form-control" maxlength="64" @bind="_name" /></label>
        <label class="form-label">Color (optional) <input class="form-control form-control-color" type="color" @bind="_color" /></label>
        <label class="form-label">Avatar (optional)
            <select class="form-select" @bind="_avatar">
                <option value="">None</option>
                <option value="fa-cat">Cat</option>
                <option value="fa-rocket">Rocket</option>
                <option value="fa-star">Star</option>
            </select>
        </label>
        <button class="btn btn-primary" disabled="@string.IsNullOrWhiteSpace(_name)" @onclick="() => _step = Step.Budget">Next</button>
        <button class="btn btn-link" @onclick="CancelAsync">Cancel</button>
    }
    else if (_step == Step.Budget)
    {
        <h3 class="h5">2. Daily homework budget</h3>
        <input class="form-control" type="number" min="1" max="1440" aria-label="Minutes per day" @bind="_budget" />
        <button class="btn" @onclick="() => _step = Step.Details">Back</button>
        @if (_editing)
        {
            <button class="btn btn-primary" @onclick="SaveEditAsync">Save changes</button>
        }
        else
        {
            <button class="btn btn-primary" @onclick="CreateAndStartAsync">Next: register card</button>
        }
        <button class="btn btn-link" @onclick="CancelAsync">Cancel</button>
    }
    else if (_step == Step.Card)
    {
        @if (_confirmReplace is not null)
        {
            <p>The lost card will stop working now. Continue to register a replacement?</p>
            <button class="btn btn-warning" @onclick="ConfirmReplaceAsync">Deactivate old card</button>
        }
        else
        {
            @switch (_reg?.Stage)
            {
                case "Waiting":
                    <h3 class="h5">3. Tap the new card now</h3>
                    <p>@_secondsLeft s left</p>
                    <button class="btn btn-outline-secondary" @onclick="SimulateNewCardAsync">Simulate new card</button>
                    break;
                case "Verifying":
                    <h3 class="h5">4. Test the card</h3>
                    <p>Captured @_reg!.Uid. Tap the same card again. @_secondsLeft s left</p>
                    <button class="btn btn-outline-secondary" @onclick="() => SimulateUidAsync(_reg!.Uid!)">Simulate test tap</button>
                    break;
                case "Verified":
                    <h3 class="h5">4. Card works</h3>
                    <p>@_name · @_budget min per day · @_reg!.Uid</p>
                    <button class="btn btn-success" @onclick="SaveCardAsync">Confirm and save</button>
                    break;
                case "Expired":
                    <p>The 30-second window timed out.</p>
                    @if (_reg!.Uid is null)
                    {
                        <button class="btn btn-primary" @onclick="() => StartCaptureAsync(null)">Try again</button>
                    }
                    else
                    {
                        <button class="btn btn-primary" @onclick="RetryTestAsync">Test the same card again</button>
                        <button class="btn" @onclick="() => StartCaptureAsync(null)">Use a different card</button>
                    }
                    break;
            }
            @if (_reg?.Error is not null) { <div class="alert alert-warning">@_reg.Error</div> }
        }
        <button class="btn btn-link" @onclick="CancelAsync">Cancel</button>
    }
</div>

@code {
    [Parameter] public EventCallback OnChanged { get; set; }
    [Parameter] public EventCallback OnClose { get; set; }

    private enum Step { List, Details, Budget, Card }
    private Step _step = Step.List;
    private List<ChildAdminDto> _children = [];
    private EnrollmentDto? _reg;
    private int? _childId, _confirmRemove, _confirmReplace;
    private bool _editing, _disposed;
    private string _name = "", _color = "#3788d8", _avatar = "";
    private int _budget = 60;
    private string? _error;
    private readonly CancellationTokenSource _cts = new();

    private int _secondsLeft => _reg is null ? 0 :
        Math.Max(0, (int)Math.Ceiling((_reg.ExpiresUtc.ToUniversalTime() - DateTime.UtcNow).TotalSeconds));

    private string ChildUrl => $"api/homework/children/{_childId}";
    private object Input => new {
        Name = _name, Color = _color,
        Avatar = string.IsNullOrEmpty(_avatar) ? null : _avatar,
        DailyBudgetMinutes = _budget
    };

    protected override async Task OnInitializedAsync()
    {
        await LoadAsync();
        _ = TickAsync();
    }

    private async Task LoadAsync() =>
        _children = await Http.GetFromJsonAsync<List<ChildAdminDto>>("api/homework/children") ?? [];

    private void Fill(ChildAdminDto c)
    {
        _childId = c.Id; _name = c.Name; _color = c.Color;
        _avatar = c.Avatar ?? ""; _budget = c.DailyBudgetMinutes;
        _error = null; _reg = null; _confirmReplace = null;
    }

    private void NewChild()
    {
        _childId = null; _name = ""; _color = "#3788d8"; _avatar = ""; _budget = 60;
        _editing = false; _error = null; _reg = null; _confirmReplace = null;
        _step = Step.Details;
    }

    private void BeginEdit(ChildAdminDto c) { Fill(c); _editing = true; _step = Step.Details; }

    private async Task CreateAndStartAsync()
    {
        var r = await Http.PostAsJsonAsync("api/homework/children", Input);
        if (!await CheckAsync(r)) return;
        _childId = (await r.Content.ReadFromJsonAsync<ChildResultDto>())!.ChildId;
        _step = Step.Card;
        await StartCaptureAsync(null);
    }

    private async Task SaveEditAsync()
    {
        if (await CheckAsync(await Http.PutAsJsonAsync(ChildUrl, Input)))
            await FinishAsync();
    }

    private async Task BeginReplace(ChildAdminDto c, int? oldTagId)
    {
        Fill(c); _editing = false; _step = Step.Card;
        if (oldTagId is not null) _confirmReplace = oldTagId;
        else await StartCaptureAsync(null);
    }

    private async Task ConfirmReplaceAsync()
    {
        var old = _confirmReplace;
        _confirmReplace = null;
        await StartCaptureAsync(old);
    }

    private async Task StartCaptureAsync(int? replaceTagId)
    {
        var r = await Http.PostAsJsonAsync($"{ChildUrl}/register-tag", new { ReplaceTagId = replaceTagId });
        if (await CheckAsync(r)) await RefreshRegistrationAsync();
        await OnChanged.InvokeAsync();
    }

    public async Task RefreshRegistrationAsync()
    {
        if (_childId is null || _step != Step.Card) return;
        var r = await Http.GetAsync($"{ChildUrl}/register-tag");
        if (r.IsSuccessStatusCode)
            _reg = await r.Content.ReadFromJsonAsync<EnrollmentDto>();
        await InvokeAsync(StateHasChanged);
    }

    private Task SimulateNewCardAsync() =>
        SimulateUidAsync("SIM" + Guid.NewGuid().ToString("N")[..10].ToUpperInvariant());

    private async Task SimulateUidAsync(string uid)
    {
        var r = await Http.PostAsJsonAsync("api/homework/simulate-tap", new { Uid = uid });
        await CheckAsync(r);
        await RefreshRegistrationAsync();
    }

    private async Task RetryTestAsync()
    {
        if (await CheckAsync(await Http.PostAsJsonAsync($"{ChildUrl}/register-tag/test", new { })))
            await RefreshRegistrationAsync();
    }

    private async Task SaveCardAsync()
    {
        if (await CheckAsync(await Http.PostAsJsonAsync($"{ChildUrl}/register-tag/save", new { })))
            await FinishAsync();
    }

    private async Task CancelAsync()
    {
        if (_childId is not null && _step == Step.Card)
            await CheckAsync(await Http.DeleteAsync($"{ChildUrl}/register-tag"));
        await FinishAsync();
    }

    private async Task RemoveAsync(int id)
    {
        if (await CheckAsync(await Http.DeleteAsync($"api/homework/children/{id}")))
        {
            _confirmRemove = null;
            await FinishAsync();
        }
    }

    private async Task FinishAsync()
    {
        _step = Step.List; _childId = null; _reg = null; _confirmReplace = null;
        await LoadAsync();
        await OnChanged.InvokeAsync();
    }

    private async Task<bool> CheckAsync(HttpResponseMessage r)
    {
        _error = null;
        if (r.IsSuccessStatusCode) return true;
        if (r.StatusCode == System.Net.HttpStatusCode.Unauthorized)
            _error = "Sign in as a parent to manage children.";
        else
        {
            try { _error = (await r.Content.ReadFromJsonAsync<ChildResultDto>())?.Error; }
            catch { _error = null; }
            _error ??= "The request failed. Try again.";
        }
        return false;
    }

    private async Task TickAsync()
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(1));
        try
        {
            while (await timer.WaitForNextTickAsync(_cts.Token))
                if (_step == Step.Card) await RefreshRegistrationAsync();
        }
        catch (OperationCanceledException) { }
    }

    public async ValueTask DisposeAsync()
    {
        if (_disposed) return;
        _disposed = true;
        _cts.Cancel();
        if (_childId is not null && _step == Step.Card)
        {
            try { await Http.DeleteAsync($"{ChildUrl}/register-tag"); } catch { }
        }
    }

    // Browser-side copies of the API records; the Blazor project doesn't reference the API.
    public sealed record ChildResultDto(bool Ok, string? Error, int? ChildId);
    public sealed record EnrollmentDto(int ChildId, string Stage, DateTime ExpiresUtc, string? Uid, string? Error);
    public sealed record TagDto(int Id, string Uid, bool IsActive, string? Label);
    public sealed record ChildAdminDto(int Id, string Name, string Color, string? Avatar,
        int DailyBudgetMinutes, bool IsDraft, List<TagDto> Tags);
}
```


### Keyboard-wedge listener: FamilyDashboard.Blazor/src/js/index.js

- Listens on document in the capture phase, so it sees keys whatever has focus, including the dark screensaver overlay.
- A burst is characters less than about 50 ms apart, ending in Enter. Human typing is slower and is left alone.
- On a scan, it wakes the screensaver if it's showing, otherwise resets the inactivity timer, then calls OnNfcScan.
- Rebuild the bundle with npm run build in FamilyDashboard.Blazor (the csproj does this during build).

```js
// FamilyDashboard.Blazor/src/js/index.js  (add near the bottom, before or after window.familyDashboard)
const nfcMaxKeyGapMs = 50;     // reader keystrokes arrive well under 50 ms apart
const nfcMinLength = 4;        // shortest plausible UID
let nfcBuffer = '';
let nfcLastKeyTime = 0;
let nfcDotNetRef = null;

function isEditable(el) {
    return el instanceof HTMLInputElement || el instanceof HTMLTextAreaElement || el?.isContentEditable;
}

function onNfcKeyDown(event) {
    if (event.ctrlKey || event.altKey || event.metaKey) return;
    const now = performance.now();
    const gap = now - nfcLastKeyTime;
    nfcLastKeyTime = now;

    if (event.key === 'Enter') {
        const uid = nfcBuffer;
        nfcBuffer = '';
        if (uid.length >= nfcMinLength && gap <= nfcMaxKeyGapMs) {
            event.preventDefault();
            event.stopPropagation();          // keep the Enter from doing anything else
            if (inactivityOverlay?.classList.contains('is-visible')) {
                wakeScreen();                 // a tap wakes the dark screensaver
            } else {
                resetInactivityTimer();
            }
            nfcDotNetRef?.invokeMethodAsync('OnNfcScan', uid).catch(() => {});
        }
        return;
    }

    if (event.key.length !== 1) return;       // Shift, Tab, arrows...
    if (isEditable(document.activeElement) && gap > nfcMaxKeyGapMs) return; // a person typing in a field
    nfcBuffer = gap <= nfcMaxKeyGapMs ? nfcBuffer + event.key : event.key;
}

document.addEventListener('keydown', onNfcKeyDown, { capture: true });

// expose on the existing window.familyDashboard object:
//   setNfcCallback: ref => { nfcDotNetRef = ref; },
//   clearNfcCallback: () => { nfcDotNetRef = null; },
```


## xUnit tests

| Test | Expected |
| --- | --- |
| First tap | Session starts, status Running |
| Second tap 5 s later | IgnoredCooldown, still Running |
| Stop at 90 s | IgnoredTooShort, still Running |
| Stop at 25 min | PendingApproval, ActiveSeconds 1500 |
| Pending, then approved | Earned stays 60 until approval, then 35 |
| Pause 20 min between 10 and 15 min of work | ActiveSeconds 1500 |
| Child tap while paused | IgnoredPaused, still Paused |
| Earned time at 25, 60, 95 min, 25 min 1 s, 12 min 59 s, 13 min, 60 min 59 s | 35, 0, 0, 35, 48, 47, 0 |
| Session of 12 min 59 s, then approved | 12 min counted, 48 min earned |
| 3:30 AM and 4:30 AM Central | Previous day, then new day |
| Left running 181 min | Auto-closed into PendingApproval |
| Started 8:30 PM Central, checked at 8:59 PM, 9:00 PM, and after midnight | Still running at 8:59 PM; closed at 9:00 PM Central with 30 min recorded, PendingApproval |
| Deactivated lost card | UnknownTag, no session |
| Onboarding with reader and with simulated taps | Card captured, tested and saved without starting a timer |
| Already registered card during onboarding | CaptureRejected; another card can still be registered |
| Capture window after 30 s | CaptureExpired; late tap doesn't start a timer |
| Cancel onboarding or save as another parent | Draft discarded; other parent can't save |
| Edit child | Details change, card stays; invalid name or budget rejected |
| Replace lost card | Old card deactivated and rejected; new card starts a timer |
| Remove child | Child hidden and cards disabled; approved history kept |

These use SQLite in-memory. Add `Microsoft.EntityFrameworkCore.Sqlite` 10.0.2 to `FamilyDashboard.Tests.csproj`; that package brings in `Microsoft.Data.Sqlite`. Only assertions the repo's `Assert` supports are used. There is no `Assert.Throws`.

```csharp
// FamilyDashboard.Tests/HomeworkServiceTests.cs
using FamilyDashboard.Api.Data;
using FamilyDashboard.Api.Entities;
using FamilyDashboard.Api.Services;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace FamilyDashboard.Tests;

internal sealed class FakeClock : IHomeworkClock
{
    public DateTime UtcNow { get; set; }
}

public class HomeworkServiceTests : IDisposable
{
    private readonly SqliteConnection _conn = new("Data Source=:memory:");
    private readonly ApplicationDbContext _db;
    private readonly FakeClock _clock = new();
    private readonly HomeworkService _svc;
    private readonly NfcEnrollmentState _enrollment = new();
    private readonly int _xavier;

    public HomeworkServiceTests()
    {
        _conn.Open();
        _db = new ApplicationDbContext(new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlite(_conn).Options);
        _db.Database.EnsureCreated();
        _db.HomeworkSettings.Add(new HomeworkSettings { Id = 1 });
        var child = new HomeworkChild { Name = "Xavier", DailyBudgetMinutes = 60 };
        _db.HomeworkChildren.Add(child);
        _db.SaveChanges();
        _xavier = child.Id;
        _db.NfcTags.Add(new NfcTag { Uid = "04A1B2C3", ChildId = _xavier });
        _db.SaveChanges();
        _svc = new HomeworkService(_db, _clock, _enrollment);
        // Tuesday 2026-12-29 16:00 Central = 22:00 UTC
        _clock.UtcNow = new DateTime(2026, 12, 29, 22, 0, 0, DateTimeKind.Utc);
    }

    private void Advance(TimeSpan by) => _clock.UtcNow += by;
    private HomeworkSession Only() => _db.HomeworkSessions.AsNoTracking().Single();

    [Fact]
    public async Task FirstTap_StartsSession()
    {
        var r = await _svc.TapAsync("04a1b2c3");           // normalization: case-insensitive
        Assert.Equal(TapOutcome.Started, r.Outcome);
        Assert.Equal(HomeworkSessionStatus.Running, Only().Status);
    }

    [Fact]
    public async Task SecondTapWithin10Seconds_IsIgnored()
    {
        await _svc.TapAsync("04A1B2C3");
        Advance(TimeSpan.FromSeconds(5));
        var r = await _svc.TapAsync("04A1B2C3");
        Assert.Equal(TapOutcome.IgnoredCooldown, r.Outcome);
        Assert.Equal(HomeworkSessionStatus.Running, Only().Status);
    }

    [Fact]
    public async Task StopBefore2Minutes_IsIgnored()
    {
        await _svc.TapAsync("04A1B2C3");
        Advance(TimeSpan.FromSeconds(90));
        var r = await _svc.TapAsync("04A1B2C3");
        Assert.Equal(TapOutcome.IgnoredTooShort, r.Outcome);
        Assert.Equal(HomeworkSessionStatus.Running, Only().Status);
    }

    [Fact]
    public async Task StopAfter2Minutes_GoesToPendingApproval()
    {
        await _svc.TapAsync("04A1B2C3");
        Advance(TimeSpan.FromMinutes(25));
        var r = await _svc.TapAsync("04A1B2C3");
        Assert.Equal(TapOutcome.Stopped, r.Outcome);
        Assert.Equal(HomeworkSessionStatus.PendingApproval, Only().Status);
        Assert.Equal(25 * 60, Only().ActiveSeconds);
    }

    [Fact]
    public async Task PendingApproval_DoesNotCountUntilParentApproves()
    {
        await _svc.SimulateTapAsync(_xavier);
        Advance(TimeSpan.FromMinutes(25));
        await _svc.SimulateTapAsync(_xavier);
        var before = (await _svc.GetTodayAsync()).Children.Single();
        Assert.Equal(60, before.EarnedMinutes);

        await _svc.ApproveAsync(Only().Id, "jonathan", null);
        var after = (await _svc.GetTodayAsync()).Children.Single();
        Assert.Equal(35, after.EarnedMinutes);
    }

    [Fact]
    public async Task PauseAndResume_ExcludePausedTime()
    {
        await _svc.SimulateTapAsync(_xavier);
        Advance(TimeSpan.FromMinutes(10));
        Assert.True(await _svc.PauseAsync(_xavier));
        Advance(TimeSpan.FromMinutes(20));                  // dinner
        Assert.True(await _svc.ResumeAsync(_xavier));
        Advance(TimeSpan.FromMinutes(15));
        await _svc.SimulateTapAsync(_xavier);
        Assert.Equal(25 * 60, Only().ActiveSeconds);
    }

    [Fact]
    public async Task ChildTapWhilePaused_DoesNotResume()
    {
        await _svc.SimulateTapAsync(_xavier);
        Advance(TimeSpan.FromMinutes(10));
        await _svc.PauseAsync(_xavier);
        Advance(TimeSpan.FromMinutes(1));
        var r = await _svc.SimulateTapAsync(_xavier);
        Assert.Equal(TapOutcome.IgnoredPaused, r.Outcome);
        Assert.Equal(HomeworkSessionStatus.Paused, Only().Status);
    }

    [Theory]
    [InlineData(60, 25 * 60, 35)]
    [InlineData(60, 60 * 60, 0)]
    [InlineData(60, 95 * 60, 0)]      // overtime clamps at 0
    [InlineData(60, 25 * 60 + 1, 35)] // partial minute is dropped
    [InlineData(60, 12 * 60 + 59, 48)]
    [InlineData(60, 13 * 60, 47)]
    [InlineData(60, 60 * 60 + 59, 0)]
    public void EarnedMinutes_NeverBelowZero(int budget, int seconds, int expected)
    {
        Assert.Equal(expected, HomeworkService.EarnedMinutes(budget, seconds));
    }

    [Theory]
    [InlineData(2026, 12, 30, 9, 30, "2026-12-29")]  // 3:30 AM Central Dec 30 still belongs to Dec 29
    [InlineData(2026, 12, 30, 10, 30, "2026-12-30")] // 4:30 AM Central Dec 30 is the new day
    public void HomeworkDay_RollsOverAt4AmCentral(int y, int mo, int d, int utcH, int utcM, string expected)
    {
        var zone = HomeworkDay.Zone("America/Chicago");
        var day = HomeworkDay.For(new DateTime(y, mo, d, utcH, utcM, 0, DateTimeKind.Utc), zone, 4);
        Assert.Equal(expected, day.ToString("yyyy-MM-dd"));
    }

    [Fact]
    public async Task ForgottenTapOut_AutoClosesAtMaxSession_AndNeedsApproval()
    {
        await _svc.SimulateTapAsync(_xavier);
        Advance(TimeSpan.FromMinutes(181));
        await _svc.GetTodayAsync();
        Assert.Equal(HomeworkSessionStatus.PendingApproval, Only().Status);
        Assert.True(Only().AutoClosed);
    }

    [Fact]
    public async Task DeactivatedLostCard_IsUnknown()
    {
        var tag = _db.NfcTags.Single();
        await _svc.SetTagActiveAsync(tag.Id, false);
        var r = await _svc.TapAsync("04A1B2C3");
        Assert.Equal(TapOutcome.UnknownTag, r.Outcome);
        Assert.Empty(_db.HomeworkSessions);
    }

    [Fact]
    public async Task PartialMinute_IsDropped_ChildEarnsMore()
    {
        await _svc.SimulateTapAsync(_xavier);
        Advance(TimeSpan.FromSeconds(12 * 60 + 59));
        await _svc.SimulateTapAsync(_xavier);
        Assert.Equal(12 * 60 + 59, Only().ActiveSeconds);   // exact duration is still stored
        await _svc.ApproveAsync(Only().Id, "jonathan", null);

        var today = (await _svc.GetTodayAsync()).Children.Single();
        Assert.Equal(48, today.EarnedMinutes);              // 60 - 12
    }

    [Theory]
    [InlineData(2026, 12, 31, 3, 0)]   // 9:00 PM Central on Dec 30
    [InlineData(2026, 12, 31, 6, 30)]  // 12:30 AM Central on Dec 31, before the 4:00 AM rollover
    public async Task ForgottenTapOut_AutoClosesAt9PmCentral(int y, int mo, int d, int utcH, int utcM)
    {
        // 8:30 PM Central on Dec 30 is 02:30 UTC on Dec 31 (CST, UTC-6).
        _clock.UtcNow = new DateTime(2026, 12, 31, 2, 30, 0, DateTimeKind.Utc);
        await _svc.SimulateTapAsync(_xavier);

        _clock.UtcNow = new DateTime(2026, 12, 31, 2, 59, 0, DateTimeKind.Utc); // 8:59 PM Central
        await _svc.GetTodayAsync();
        Assert.Equal(HomeworkSessionStatus.Running, Only().Status);

        _clock.UtcNow = new DateTime(y, mo, d, utcH, utcM, 0, DateTimeKind.Utc);
        await _svc.GetTodayAsync();
        var session = Only();
        Assert.True(session.AutoClosed);
        Assert.Equal(HomeworkSessionStatus.PendingApproval, session.Status);
        Assert.Equal(new DateTime(2026, 12, 31, 3, 0, 0), session.EndedUtc!.Value);
        Assert.Equal(30 * 60, session.ActiveSeconds);
    }

    private async Task EnrollWithSimulationAsync(int childId, string uid)
    {
        Assert.True((await _svc.StartRegistrationAsync(childId, "parent-1", null)).Ok);
        Assert.Equal(TapOutcome.CaptureRegistered, (await _svc.SimulateCardAsync(uid)).Outcome);
        Assert.Equal(TapOutcome.CaptureVerified, (await _svc.SimulateCardAsync(uid)).Outcome);
        Assert.True((await _svc.SaveRegistrationAsync(childId, "parent-1")).Ok);
    }

    [Fact]
    public async Task Onboarding_CapturesTestsAndSavesCard_WithoutStartingTimer()
    {
        var created = await _svc.CreateChildAsync(new ChildInput("Thomas", "#2e8b57", "fa-rocket", 45));
        var id = created.ChildId!.Value;
        Assert.False(_db.HomeworkChildren.AsNoTracking().Single(c => c.Id == id).IsActive);

        Assert.True((await _svc.StartRegistrationAsync(id, "parent-1", null)).Ok);
        Assert.Equal(TapOutcome.CaptureRegistered, (await _svc.TapAsync("04-d4-e5-f6")).Outcome);
        Assert.False((await _svc.SaveRegistrationAsync(id, "parent-1")).Ok);   // not tested yet
        Assert.Equal(TapOutcome.CaptureRejected, (await _svc.TapAsync("04FFFFFF")).Outcome);
        Assert.Equal(TapOutcome.CaptureVerified, (await _svc.TapAsync("04D4E5F6")).Outcome);
        Assert.True((await _svc.SaveRegistrationAsync(id, "parent-1")).Ok);

        Assert.Empty(_db.HomeworkSessions);
        var saved = _db.HomeworkChildren.AsNoTracking().Single(c => c.Id == id);
        Assert.True(saved.IsActive);
        Assert.Equal(45, saved.DailyBudgetMinutes);
        Assert.Equal(id, _db.NfcTags.AsNoTracking().Single(t => t.Uid == "04D4E5F6").ChildId);

        Advance(TimeSpan.FromSeconds(11));
        Assert.Equal(TapOutcome.Started, (await _svc.TapAsync("04D4E5F6")).Outcome);
    }

    [Fact]
    public async Task Onboarding_WorksWithSimulatedTaps()
    {
        var id = (await _svc.CreateChildAsync(new ChildInput("Thomas", null, null, 30))).ChildId!.Value;
        Assert.True((await _svc.StartRegistrationAsync(id, "parent-1", null)).Ok);

        // An existing child's Simulate tap button represents that child's registered card.
        Assert.Equal(TapOutcome.CaptureRejected, (await _svc.SimulateTapAsync(_xavier)).Outcome);
        Assert.Empty(_db.HomeworkSessions);

        Assert.Equal(TapOutcome.CaptureRegistered, (await _svc.SimulateCardAsync("SIM123456")).Outcome);
        Assert.Equal(TapOutcome.CaptureVerified, (await _svc.SimulateCardAsync("SIM123456")).Outcome);
        Assert.True((await _svc.SaveRegistrationAsync(id, "parent-1")).Ok);
        Assert.Equal(TapOutcome.Started, (await _svc.SimulateTapAsync(id)).Outcome);
    }

    [Fact]
    public async Task Onboarding_RejectsAlreadyRegisteredCard()
    {
        var id = (await _svc.CreateChildAsync(new ChildInput("Thomas", null, null, 30))).ChildId!.Value;
        await _svc.StartRegistrationAsync(id, "parent-1", null);

        var r = await _svc.TapAsync("04a1b2c3");           // Xavier's card
        Assert.Equal(TapOutcome.CaptureRejected, r.Outcome);
        Assert.Empty(_db.HomeworkSessions);
        Assert.Equal(_xavier, _db.NfcTags.AsNoTracking().Single().ChildId);

        Assert.Equal(TapOutcome.CaptureRegistered, (await _svc.TapAsync("04D4E5F6")).Outcome);
    }

    [Fact]
    public async Task Onboarding_ExpiresAfter30Seconds()
    {
        var id = (await _svc.CreateChildAsync(new ChildInput("Thomas", null, null, 30))).ChildId!.Value;
        await _svc.StartRegistrationAsync(id, "parent-1", null);
        Advance(TimeSpan.FromSeconds(30));

        Assert.Equal(TapOutcome.CaptureExpired, (await _svc.TapAsync("04A1B2C3")).Outcome);
        Assert.Empty(_db.HomeworkSessions);
        Assert.False((await _svc.SaveRegistrationAsync(id, "parent-1")).Ok);

        Advance(TimeSpan.FromSeconds(30));
        Assert.Equal(TapOutcome.Started, (await _svc.TapAsync("04A1B2C3")).Outcome);
    }

    [Fact]
    public async Task Onboarding_CancelDiscardsDraft_AndOtherParentCannotSave()
    {
        var id = (await _svc.CreateChildAsync(new ChildInput("Thomas", null, null, 30))).ChildId!.Value;
        await _svc.StartRegistrationAsync(id, "parent-1", null);
        await _svc.TapAsync("04D4E5F6");
        await _svc.TapAsync("04D4E5F6");

        Assert.False((await _svc.SaveRegistrationAsync(id, "parent-2")).Ok);
        Assert.True((await _svc.CancelRegistrationAsync(id, "parent-1")).Ok);
        Assert.Empty(_db.HomeworkChildren.Where(c => c.Id == id));
        Assert.Equal(1, _db.NfcTags.Count());
        Assert.True(_enrollment.Current is null);
    }

    [Fact]
    public async Task EditChild_ChangesDetailsWithoutChangingCard()
    {
        var r = await _svc.UpdateChildAsync(_xavier, new ChildInput("Xavier P.", "#ff0000", "fa-star", 40));
        Assert.True(r.Ok);
        var child = _db.HomeworkChildren.AsNoTracking().Single();
        Assert.Equal("Xavier P.", child.Name);
        Assert.Equal(40, child.DailyBudgetMinutes);
        Assert.Equal("04A1B2C3", _db.NfcTags.AsNoTracking().Single().Uid);

        Assert.False((await _svc.UpdateChildAsync(_xavier, new ChildInput("", null, null, 40))).Ok);
        Assert.False((await _svc.UpdateChildAsync(_xavier, new ChildInput("Xavier", null, null, 0))).Ok);
    }

    [Fact]
    public async Task ReplaceLostCard_DeactivatesOldCard_AndRegistersNewOne()
    {
        var oldId = _db.NfcTags.Single().Id;
        Assert.True((await _svc.StartRegistrationAsync(_xavier, "parent-1", oldId)).Ok);
        Assert.False(_db.NfcTags.AsNoTracking().Single(t => t.Id == oldId).IsActive);

        Assert.Equal(TapOutcome.CaptureRejected, (await _svc.TapAsync("04A1B2C3")).Outcome);
        Assert.Equal(TapOutcome.CaptureRegistered, (await _svc.TapAsync("04D4E5F6")).Outcome);
        Assert.Equal(TapOutcome.CaptureVerified, (await _svc.TapAsync("04D4E5F6")).Outcome);
        Assert.True((await _svc.SaveRegistrationAsync(_xavier, "parent-1")).Ok);

        Advance(TimeSpan.FromSeconds(11));
        Assert.Equal(TapOutcome.UnknownTag, (await _svc.TapAsync("04A1B2C3")).Outcome);
        Assert.Equal(TapOutcome.Started, (await _svc.TapAsync("04D4E5F6")).Outcome);
    }

    [Fact]
    public async Task RemoveChild_DisablesCards_AndKeepsHistory()
    {
        await _svc.SimulateTapAsync(_xavier);
        Advance(TimeSpan.FromMinutes(10));
        await _svc.SimulateTapAsync(_xavier);
        await _svc.ApproveAsync(Only().Id, "jonathan", null);

        Assert.True((await _svc.RemoveChildAsync(_xavier)).Ok);

        var child = _db.HomeworkChildren.AsNoTracking().Single();
        Assert.False(child.IsActive);
        Assert.True(child.DeletedUtc is not null);
        Assert.Equal(HomeworkSessionStatus.Approved, Only().Status);
        Assert.Empty((await _svc.GetTodayAsync()).Children);
        Assert.Equal(TapOutcome.UnknownTag, (await _svc.TapAsync("04A1B2C3")).Outcome);
    }

    public void Dispose() { _db.Dispose(); _conn.Dispose(); }
}
```

```bash
dotnet run --project FamilyDashboard.Tests
```


## Phase 2: reader on the Pi

1. **Confirm the reader is a keyboard.** Plug it in and check lsusb and libinput. A keyboard-wedge reader appears as a second keyboard.
2. **Record the output format.** Open a text editor, tap each card, and note the characters, letter case, any separators, and whether Enter follows. Enrollment stores whatever the reader types, after normalization strips separators and upper-cases letters.
3. **Check the keyboard layout.** If the reader types letters or symbols, the Pi's layout must be US. Digits-only decimal output is safe on any layout.
4. **Run Chromium in kiosk mode.** Open the dashboard at ?tab=homework so taps land on the Homework tab. The page must be the focused window; a keyboard reader types into whatever has focus.
5. **Keep the screen reachable.** Turn off screen blanking in Raspberry Pi OS so the browser window stays active. The dashboard's own screensaver is fine, because a tap wakes it.
6. **Register cards.** Sign in as a parent on ?tab=homework and open Manage children. Add a child, or choose Replace card for a child added with a simulated card. Tap the new card, tap it again to test, and save.
7. **Test the rules on the wall.** Start, double-tap within 10 s, stop after 2 min, pause as a parent, approve, and tap while the screensaver is dark.

```bash
# On the Pi, see how the reader enumerates and what it types
lsusb
sudo libinput list-devices | grep -i -A2 keyboard     # the reader shows up as a keyboard

# Watch raw key events from the reader (Ctrl+C to stop)
sudo libinput debug-events --device /dev/input/eventN

# Or just open a text editor and tap a card: note the characters and whether Enter follows.

# Chromium kiosk (Raspberry Pi OS with desktop, Wayland/labwc autostart example)
chromium-browser --kiosk --noerrdialogs --disable-infobars \
  --check-for-update-interval=31536000 \
  https://<your-app>.azurewebsites.net/?tab=homework
```

On Raspberry Pi OS Bookworm the desktop autostart file is usually `~/.config/labwc/autostart` on Wayland or `~/.config/lxsession/LXDE-pi/autostart` on X11. Put the Chromium line there so the kiosk starts at boot.


## Hardware options

Options only; you buy whatever you pick. Links and prices were checked on Dec 31, 2026 and can change.

| Part | Option | Price | Notes |
| --- | --- | --- | --- |
| Reader | BlissKiss 125 kHz / 13.56 MHz USB reader | $12.99 | Listing says no drivers and that it types UIDs |
| Reader | FissaiD 13.56 MHz USB reader/writer | $29.96 | Lists keyboard emulation, 28 output formats, default 10-digit UID |
| Reader | 13.56 MHz / 125 kHz reader with keyboard emulator | Not shown | Listing says it reads the UID automatically with a keyboard emulator |
| Tags | NTAG215 stickers, 10 pack | $6.99 | Round stickers; put them on a card or fob for the reel |
| Tags | NTAG215 PVC cards, 10 pack | $6.99 | Card size fits a badge holder |
| Tags | NTAG215 PVC cards, 20 pack | $9.49 | Credit-card size, 54 × 85.5 mm |
| Reels | 3 pack retractable reel with clear vertical holder | $4.79 | Enough for three kids |
| Reels | QREEL 2 pack retractable reel with swivel clip | $5.99 | Clip to a hook or rail by the display |
| Reels | 30 pack reels with vertical card holders | $19.99 | Bulk, more than needed |
| Reels | TAPro retractable reel kit with NFC card | $29.00 | Comes with its own NFC review card |

- [BlissKiss dual-frequency USB reader](https://www.amazon.com/BlissKiss-125KHz-RFID-Reader-Card/dp/B0FJ1X7QFJ) (Amazon)
- [FissaiD 13.56 MHz USB reader/writer](https://www.amazon.com/FissaiD-RFID-Reader-Writer-13-56Mhz/dp/B07R4K6KHG) (Amazon)
- [13.56 MHz / 125 kHz reader with keyboard emulator](https://www.amazon.com/13-56MHz-125KHz-Contactless-Keyboard-Emulator/dp/B0FCM45L2H) (Amazon)
- [NTAG215 stickers, 10 pack](https://www.amazon.com/100pieces-Ntag215-NFC-Compatible-NFC%C2%A1%C2%A3Black/dp/B09724BTLV) (Amazon)
- [NTAG215 PVC cards, 10 pack](https://www.amazon.com/NTAG215-Waterproof-Compatible-Android-Enabled/dp/B0CLKNPKQQ) (Amazon)
- [NTAG215 PVC cards, 20 pack](https://www.amazon.com/NFC-Business-Rewritabl-Programmable-Compatible/dp/B0DJX5MQM4) (Amazon)
- [3 pack retractable reel with clear holder](https://www.amazon.com/Retractable-Vertical-Extra-Long-Standard-Teachers/dp/B0GGB12NNZ) (Amazon)
- [QREEL 2 pack retractable reel](https://www.amazon.com/OFES-Retractable-Holder-Alligator-Translucent/dp/B07W4N252B) (Amazon)
- [30 pack retractable reels with holders](https://www.amazon.com/Retractable-Vertical-Holders-Teacher-Student/dp/B0FV3GM4F1) (Amazon)
- [TAPro retractable reel kit with NFC card](https://shop.com/products/10474640408851/retractable-badge-reel-kit-with-carabiner-tapro-nfc-review-card) (Shop.com)

The adhesive badge-reel listing from the Dec 22 plan now returns a 404, so it is left off. Before buying a reader, make sure the listing says keyboard emulation or that it types the UID.
