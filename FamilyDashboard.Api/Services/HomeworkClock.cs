namespace FamilyDashboard.Api.Services;

public interface IHomeworkClock
{
    DateTime UtcNow { get; }
}

public sealed class SystemHomeworkClock : IHomeworkClock
{
    public DateTime UtcNow => DateTime.UtcNow;
}

public static class HomeworkDay
{
    public static TimeZoneInfo Zone(string id)
    {
        try
        {
            return TimeZoneInfo.FindSystemTimeZoneById(id);
        }
        catch (TimeZoneNotFoundException)
        {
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
