using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using AmnaScheduler.Api.Bookings;
using AmnaScheduler.Api.Data;
using AmnaScheduler.Api.Endpoints;
using AmnaScheduler.Api.Scheduling;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddDbContext<AppDbContext>(o =>
    o.UseNpgsql(builder.Configuration.GetConnectionString("Default")));
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddScoped<SlotService>();
builder.Services.AddScoped<BookingService>();
builder.Services.AddProblemDetails();
builder.Services.ConfigureHttpJsonOptions(o => o.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));

builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    AddPerIpPolicy(o, "public", builder.Configuration.GetValue("RateLimits:PublicPerMinute", 60));
    AddPerIpPolicy(o, "booking", builder.Configuration.GetValue("RateLimits:BookingPerMinute", 20));
});

var app = builder.Build();

app.UseExceptionHandler();
app.UseRateLimiter();
app.MapPublicEndpoints();
app.MapBookingEndpoints();

if (app.Environment.IsDevelopment())
{
    await DevSeeder.RunAsync(app.Services, app.Configuration);
}

app.Run();

static void AddPerIpPolicy(Microsoft.AspNetCore.RateLimiting.RateLimiterOptions o, string name, int perMinute) =>
    o.AddPolicy(name, ctx => RateLimitPartition.GetFixedWindowLimiter(
        ctx.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = perMinute, Window = TimeSpan.FromMinutes(1) }));

public partial class Program;
