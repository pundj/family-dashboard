using System.Net;
using System.Net.Http.Json;
using System.Reflection;
using FamilyDashboard.Blazor.Models.Calendar;
using FamilyDashboard.Blazor.Modules.Tiles;

namespace FamilyDashboard.Tests;

public class CalendarConfigurationTests
{
    [Fact]
    public async Task PreferencesKeepOnlyConfiguredCalendarsAndUpdateNames()
    {
        var stored = new CalendarPreferences
        {
            Calendars = new()
            {
                ["old"] = new() { CalendarId = "old", DisplayName = "Old" },
                ["keep"] = new() { CalendarId = "old", DisplayName = "Previous", IsVisible = false }
            }
        };
        var handler = new PreferencesHandler(stored);
        var calendar = CreateCalendar(handler, ["keep", "new"], new() { ["keep"] = "Updated", ["new"] = "New" });

        await LoadPreferences(calendar);

        var preferences = GetPreferences(calendar);
        Assert.Equal(2, preferences.Calendars.Count);
        Assert.False(preferences.Calendars.ContainsKey("old"));
        Assert.Equal("Updated", preferences.Calendars["keep"].DisplayName);
        Assert.Equal("keep", preferences.Calendars["keep"].CalendarId);
        Assert.False(preferences.Calendars["keep"].IsVisible);
        Assert.Equal("New", preferences.Calendars["new"].DisplayName);
        Assert.True(handler.Saved is not null && !handler.Saved.Calendars.ContainsKey("old"));
    }

    [Fact]
    public async Task EmptyConfigurationRemovesAllStoredCalendars()
    {
        var handler = new PreferencesHandler(new CalendarPreferences
        {
            Calendars = new() { ["old"] = new() { CalendarId = "old" } }
        });
        var calendar = CreateCalendar(handler, [], new());

        await LoadPreferences(calendar);

        Assert.Empty(GetPreferences(calendar).Calendars);
        Assert.True(handler.Saved is not null && handler.Saved.Calendars.Count == 0);
    }

    [Fact]
    public async Task ConfiguredCalendarsRemainAvailableWhenPreferencesCannotBeLoaded()
    {
        var handler = new PreferencesHandler(null);
        var calendar = CreateCalendar(handler, ["new"], new() { ["new"] = "New" });

        await LoadPreferences(calendar);

        Assert.Single(GetPreferences(calendar).Calendars);
        Assert.Equal("New", GetPreferences(calendar).Calendars["new"].DisplayName);
        Assert.True(handler.Saved is null);
    }

    private static Calendar CreateCalendar(PreferencesHandler handler, List<string> ids, Dictionary<string, string> names)
    {
        var calendar = new Calendar();
        typeof(Calendar).GetProperty("HttpClient", BindingFlags.NonPublic | BindingFlags.Instance)!
            .SetValue(calendar, new HttpClient(handler) { BaseAddress = new Uri("https://example.test/") });
        typeof(Calendar).GetField("_configuredCalendarIds", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(calendar, ids);
        typeof(Calendar).GetField("_customCalendarNames", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(calendar, names);
        return calendar;
    }

    private static Task LoadPreferences(Calendar calendar) =>
        (Task)typeof(Calendar).GetMethod("LoadPreferencesAsync", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(calendar, null)!;

    private static CalendarPreferences GetPreferences(Calendar calendar) =>
        (CalendarPreferences)typeof(Calendar).GetField("_calendarPreferences", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(calendar)!;

    private sealed class PreferencesHandler(CalendarPreferences? stored) : HttpMessageHandler
    {
        public CalendarPreferences? Saved { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (request.Method == HttpMethod.Get)
            {
                return stored is null
                    ? new HttpResponseMessage(HttpStatusCode.ServiceUnavailable)
                    : new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(stored) };
            }

            Saved = await request.Content!.ReadFromJsonAsync<CalendarPreferences>(cancellationToken: cancellationToken);
            return new HttpResponseMessage(HttpStatusCode.OK);
        }
    }
}
