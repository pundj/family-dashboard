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
    public string? Avatar { get; set; }
    public int DailyBudgetMinutes { get; set; } = 60;
    public int SortOrder { get; set; }
    public bool IsActive { get; set; } = true;
    public bool IsDraft { get; set; }
    public DateTime? DeletedUtc { get; set; }
    public List<NfcTag> Tags { get; set; } = [];
    public List<HomeworkSession> Sessions { get; set; } = [];
}

public class NfcTag
{
    public int Id { get; set; }
    public string Uid { get; set; } = "";
    public int? ChildId { get; set; }
    public HomeworkChild? Child { get; set; }
    public NfcTagRole Role { get; set; } = NfcTagRole.Child;
    public string? Label { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTimeOffset? LastTapUtc { get; set; }
}

public class HomeworkSession
{
    public int Id { get; set; }
    public int ChildId { get; set; }
    public HomeworkChild Child { get; set; } = null!;
    public string LocalDate { get; set; } = "";
    public HomeworkSessionStatus Status { get; set; }
    public DateTime StartedUtc { get; set; }
    public DateTime? EndedUtc { get; set; }
    public int PausedSeconds { get; set; }
    public DateTime? PauseStartedUtc { get; set; }
    public int? ActiveSeconds { get; set; }
    public int BudgetMinutesSnapshot { get; set; }
    public string? ApprovedBy { get; set; }
    public DateTime? ApprovedUtc { get; set; }
    public bool AutoClosed { get; set; }
    public bool ParentAdjusted { get; set; }
    public string? Notes { get; set; }
}

public class HomeworkSettings
{
    public int Id { get; set; } = 1;
    public int RolloverHourLocal { get; set; } = 4;
    public string TimeZoneId { get; set; } = "America/Chicago";
    public int DoubleTapCooldownSeconds { get; set; } = 10;
    public int MinSessionMinutes { get; set; } = 2;
    public int MaxSessionMinutes { get; set; } = 180;
    public string? AutoCloseTimeLocal { get; set; } = "21:00";
}
