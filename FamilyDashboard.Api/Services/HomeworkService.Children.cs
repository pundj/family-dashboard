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
            old.IsActive = false;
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
                LastTapUtc = new DateTimeOffset(DateTime.SpecifyKind(clock.UtcNow, DateTimeKind.Utc))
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
                db.HomeworkChildren.Remove(child);
                await db.SaveChangesAsync(ct);
            }
            return new ChildResult(true, ChildId: id);
        }, ct);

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
                return clock.UtcNow < e.ExpiresUtc + CaptureWindow
                    ? new TapResult(TapOutcome.CaptureExpired, "Card registration timed out. Start it again.", e.ChildId)
                    : null;

            default:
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
