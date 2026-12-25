using System.Threading.RateLimiting;
using AmnaScheduler.Api.Data;
using AmnaScheduler.Api.Endpoints;
using AmnaScheduler.Api.Scheduling;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddDbContext<AppDbContext>(o =>
    o.UseNpgsql(builder.Configuration.GetConnectionString("Default")));
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddScoped<SlotService>();
builder.Services.AddProblemDetails();

builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    o.AddPolicy("public", ctx => RateLimitPartition.GetFixedWindowLimiter(
        ctx.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 60, Window = TimeSpan.FromMinutes(1) }));
});

var app = builder.Build();

app.UseExceptionHandler();
app.UseRateLimiter();
app.MapPublicEndpoints();

if (app.Environment.IsDevelopment())
{
    await DevSeeder.RunAsync(app.Services, app.Configuration);
}

app.Run();

public partial class Program;
