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
