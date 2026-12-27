using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using AmnaScheduler.Api.Admin;
using AmnaScheduler.Api.Auth;
using AmnaScheduler.Api.Bookings;
using AmnaScheduler.Api.Data;
using AmnaScheduler.Api.Domain;
using AmnaScheduler.Api.Email;
using AmnaScheduler.Api.Endpoints;
using AmnaScheduler.Api.Scheduling;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddDbContext<AppDbContext>(o =>
    o.UseNpgsql(builder.Configuration.GetConnectionString("Default")));
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddScoped<SlotService>();
builder.Services.AddScoped<BookingService>();
builder.Services.AddScoped<AuthService>();
builder.Services.AddScoped<AdminService>();
builder.Services.AddSingleton<NoteProtector>();
builder.Services.AddSingleton<IGoogleTokenValidator, GoogleTokenValidator>();
builder.Services.AddSingleton<IAppEmailSender, LoggingEmailSender>();
builder.Services.AddProblemDetails();
builder.Services.ConfigureHttpJsonOptions(o => o.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));

// Accounts: email/password and Google, with roles Admin (the coach) and Client.
builder.Services.AddIdentityCore<AppUser>(o =>
    {
        o.User.RequireUniqueEmail = true;
        o.SignIn.RequireConfirmedEmail = true;
        o.Password.RequiredLength = 8;
        o.Password.RequireDigit = true;
        o.Password.RequireUppercase = false;
        o.Password.RequireLowercase = false;
        o.Password.RequireNonAlphanumeric = false;
        o.Lockout.MaxFailedAccessAttempts = 5;
        o.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
    })
    .AddRoles<IdentityRole<int>>()
    .AddEntityFrameworkStores<AppDbContext>()
    .AddSignInManager()
    .AddDefaultTokenProviders();

builder.Services.AddAuthentication(IdentityConstants.ApplicationScheme).AddIdentityCookies();
builder.Services.ConfigureApplicationCookie(o =>
{
    // The website and API share one origin, so a strict, script-proof cookie is all we need.
    o.Cookie.Name = "amna.auth";
    o.Cookie.HttpOnly = true;
    o.Cookie.SameSite = SameSiteMode.Strict;
    o.Cookie.SecurePolicy = builder.Environment.IsProduction() ? CookieSecurePolicy.Always : CookieSecurePolicy.SameAsRequest;
    o.ExpireTimeSpan = TimeSpan.FromDays(14);
    o.SlidingExpiration = true;
    // An API answers 401/403 instead of redirecting to a login page.
    o.Events.OnRedirectToLogin = ctx => { ctx.Response.StatusCode = StatusCodes.Status401Unauthorized; return Task.CompletedTask; };
    o.Events.OnRedirectToAccessDenied = ctx => { ctx.Response.StatusCode = StatusCodes.Status403Forbidden; return Task.CompletedTask; };
});

builder.Services.AddAuthorizationBuilder()
    .AddPolicy(Policies.Client, p => p.RequireRole(Roles.Client))
    .AddPolicy(Policies.Admin, p => p.RequireRole(Roles.Admin));

builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    AddPerIpPolicy(o, "public", builder.Configuration.GetValue("RateLimits:PublicPerMinute", 60));
    AddPerIpPolicy(o, "booking", builder.Configuration.GetValue("RateLimits:BookingPerMinute", 20));
    AddPerIpPolicy(o, "auth", builder.Configuration.GetValue("RateLimits:AuthPerMinute", 10));
});

var app = builder.Build();

// Fail at startup, not on the first note, if the notes key is missing or invalid.
app.Services.GetRequiredService<NoteProtector>();

app.UseExceptionHandler();
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();
app.MapPublicEndpoints();
app.MapAuthEndpoints();
app.MapBookingEndpoints();
app.MapAdminEndpoints();

if (app.Environment.IsDevelopment())
{
    await Seeder.SeedDevelopmentAsync(app.Services);
}
if (!app.Environment.IsEnvironment("Testing"))
{
    await Seeder.SeedAdminAsync(app.Services, app.Configuration);
}

app.Run();

static void AddPerIpPolicy(Microsoft.AspNetCore.RateLimiting.RateLimiterOptions o, string name, int perMinute) =>
    o.AddPolicy(name, ctx => RateLimitPartition.GetFixedWindowLimiter(
        ctx.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = perMinute, Window = TimeSpan.FromMinutes(1) }));

public partial class Program;
