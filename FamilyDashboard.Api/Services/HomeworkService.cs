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

        tag.LastTapUtc = new DateTimeOffset(DateTime.SpecifyKind(now, DateTimeKind.Utc));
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
        if (active && !tag.IsActive) return false;
        tag.IsActive = active;
        await db.SaveChangesAsync(ct);
        return true;
    }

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
