using FamilyDashboard.Api;
using FamilyDashboard.Api.Data;
using FamilyDashboard.Api.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using System.Net.Http.Headers;

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults();

builder.Services.AddControllers();
builder.Services.AddMemoryCache();
builder.Services.AddHttpClient("OpenMeteo", client => client.BaseAddress = new Uri("https://api.open-meteo.com/v1/"));
builder.Services.AddHttpClient("Nws", client =>
{
    client.BaseAddress = new Uri("https://api.weather.gov/");
    client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/geo+json"));
    client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
    client.DefaultRequestHeaders.UserAgent.ParseAdd("FamilyDashboard/1.0 (+https://github.com/pundj/family-dashboard)");
});

var connectionString = builder.Configuration.GetConnectionString("DefaultConnection")
    ?? "Data Source=App_Data/familydashboard.db";

var appDataDirectory = Path.Combine(builder.Environment.ContentRootPath, "App_Data");
Directory.CreateDirectory(appDataDirectory);

builder.Services.AddDbContext<ApplicationDbContext>(options =>
    options.UseSqlite(connectionString));

builder.Services
    .AddIdentityCore<IdentityUser>(options =>
    {
        options.Password.RequireDigit = false;
        options.Password.RequireLowercase = false;
        options.Password.RequireUppercase = false;
        options.Password.RequireNonAlphanumeric = false;
        options.Password.RequiredLength = 8;
    })
    .AddEntityFrameworkStores<ApplicationDbContext>()
    .AddSignInManager();

builder.Services
    .AddAuthentication(IdentityConstants.ApplicationScheme)
    .AddIdentityCookies();

builder.Services.ConfigureApplicationCookie(options =>
{
    options.Cookie.HttpOnly = true;
    options.Cookie.SameSite = SameSiteMode.Strict;
    options.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
    options.SlidingExpiration = true;
    options.Events.OnRedirectToLogin = ctx => { ctx.Response.StatusCode = StatusCodes.Status401Unauthorized; return Task.CompletedTask; };
    options.Events.OnRedirectToAccessDenied = ctx => { ctx.Response.StatusCode = StatusCodes.Status403Forbidden; return Task.CompletedTask; };
});

builder.Services.AddAuthorization();

builder.Services.Configure<SmartThingsOptions>(builder.Configuration.GetSection("SmartThings"));
builder.Services.AddScoped<ISmartThingsCredentialStore, SmartThingsCredentialStore>();
builder.Services.AddScoped<ISmartThingsProxyService, SmartThingsProxyService>();
builder.Services.AddScoped<IWeatherProxyService, WeatherProxyService>();
builder.Services.AddSingleton<IHomeworkClock, SystemHomeworkClock>();
builder.Services.AddSingleton<NfcEnrollmentState>();
builder.Services.AddScoped<HomeworkService>();
builder.Services.AddScoped<IHomeworkService>(sp => sp.GetRequiredService<HomeworkService>());

var app = builder.Build();

using (var scope = app.Services.CreateScope())
{
    var dbContext = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
    dbContext.Database.EnsureCreated();

    dbContext.Database.ExecuteSqlRaw(@"
        CREATE TABLE IF NOT EXISTS CalendarPreferences (
            PreferenceKey TEXT NOT NULL CONSTRAINT PK_CalendarPreferences PRIMARY KEY,
            PreferencesJson TEXT NOT NULL,
            UpdatedUtc TEXT NOT NULL
        );");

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
}

if (app.Environment.IsDevelopment())
{
    app.UseWebAssemblyDebugging();
}

app.UseBlazorFrameworkFiles();
app.UseStaticFiles();

app.UseRouting();
app.UseAuthentication();
app.UseAuthorization();

app.MapControllers();
app.MapDefaultEndpoints();
app.MapFallbackToFile("index.html");

app.Run();
