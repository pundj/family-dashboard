namespace FamilyDashboard.Blazor.Models.Homework;

public sealed record TapResultDto(TapOutcome Outcome, string Message, int? ChildId = null, string? ChildName = null);

public enum TapOutcome
{
    Started, Stopped, IgnoredCooldown, IgnoredTooShort, IgnoredPaused,
    IgnoredPendingApproval, UnknownTag, ParentTag,
    CaptureRegistered, CaptureRejected, CaptureVerified, CaptureExpired
}

public sealed record HomeworkTodayDto(string LocalDate, List<HomeworkChildTodayDto> Children);

public sealed record HomeworkChildTodayDto(
    int ChildId, string Name, string Color, int BudgetMinutes, string Status, int? OpenSessionId,
    int LiveSeconds, int ApprovedSeconds, int EarnedMinutes, List<int> PendingSessionIds, string? Avatar = null);

public sealed record ChildResultDto(bool Ok, string? Error, int? ChildId);
public sealed record EnrollmentDto(int ChildId, string Stage, DateTime ExpiresUtc, string? Uid, string? Error);
public sealed record TagDto(int Id, string Uid, bool IsActive, string? Label);
public sealed record ChildAdminDto(int Id, string Name, string Color, string? Avatar,
    int DailyBudgetMinutes, bool IsDraft, List<TagDto> Tags);
public sealed record HomeworkAuthStatusDto(bool IsAuthenticated, string? UserName);
