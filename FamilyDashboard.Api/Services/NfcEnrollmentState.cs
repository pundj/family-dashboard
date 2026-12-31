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
