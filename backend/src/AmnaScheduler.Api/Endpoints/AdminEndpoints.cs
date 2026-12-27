using AmnaScheduler.Api.Admin;
using AmnaScheduler.Api.Auth;
using AmnaScheduler.Api.Domain;

namespace AmnaScheduler.Api.Endpoints;

/// <summary>The coach's portal. Every route requires the Admin role.</summary>
public static class AdminEndpoints
{
    private const int MaxRangeDays = 92;

    public static void MapAdminEndpoints(this IEndpointRouteBuilder app)
    {
        var admin = app.MapGroup("/api/admin").RequireAuthorization(Policies.Admin).RequireRateLimiting("public");

        admin.MapGet("/summary", async (AdminService service, CancellationToken ct) =>
            Results.Ok(await service.SummaryAsync(ct)));

        // Bookings
        admin.MapGet("/bookings", async (DateOnly from, DateOnly to, string? status, AdminService service, CancellationToken ct) =>
        {
            if (to < from || to.DayNumber - from.DayNumber > MaxRangeDays)
                return Validation("to", $"Range must be 0 to {MaxRangeDays} days.");
            BookingStatus? filter = null;
            if (!string.IsNullOrEmpty(status))
            {
                if (!TryParse<BookingStatus>(status, out var parsed)) return Validation("status", "Unknown status.");
                filter = parsed;
            }
            return Results.Ok(await service.ListBookingsAsync(from, to, filter, ct));
        });

        admin.MapPost("/bookings/{id:int}/status", async (int id, SetStatusRequest request, AdminService service, CancellationToken ct) =>
            TryParse<BookingStatus>(request.Status, out var status)
                ? ToResult(await service.SetStatusAsync(id, status, ct))
                : Validation("status", "Unknown status."));

        admin.MapPost("/bookings/{id:int}/payment", async (int id, SetPaymentRequest request, AdminService service, CancellationToken ct) =>
            TryParse<PaymentStatus>(request.Status, out var status)
                ? ToResult(await service.SetPaymentAsync(id, status, ct))
                : Validation("status", "Unknown payment status."));

        admin.MapPut("/bookings/{id:int}/note", async (int id, SetNoteRequest request, AdminService service, CancellationToken ct) =>
            request.Note?.Length > AdminValidation.MaxNoteLength
                ? Validation("note", $"At most {AdminValidation.MaxNoteLength} characters.")
                : ToResult(await service.SetNoteAsync(id, request.Note, ct)));

        // Availability
        admin.MapGet("/availability", async (AdminService service, CancellationToken ct) =>
            Results.Ok(await service.GetAvailabilityAsync(ct)));

        admin.MapPut("/availability/weekly", async (List<WeeklyRuleDto> rules, AdminService service, CancellationToken ct) =>
        {
            var errors = AdminValidation.ValidateWeekly(rules);
            return errors.Count > 0 ? Results.ValidationProblem(errors) : Results.Ok(await service.ReplaceWeeklyAsync(rules, ct));
        });

        admin.MapPost("/availability/overrides", async (CreateOverrideRequest request, AdminService service, CancellationToken ct) =>
        {
            var errors = AdminValidation.ValidateOverride(request, out var type);
            return errors.Count > 0 ? Results.ValidationProblem(errors) : Results.Ok(await service.AddOverrideAsync(request, type, ct));
        });

        admin.MapDelete("/availability/overrides/{id:int}", async (int id, AdminService service, CancellationToken ct) =>
            await service.DeleteOverrideAsync(id, ct) ? Results.NoContent() : Problem(AdminError.NotFound));

        // Settings
        admin.MapGet("/settings", async (AdminService service, CancellationToken ct) =>
            Results.Ok(await service.GetSettingsAsync(ct)));

        admin.MapPut("/settings", async (SettingsDto request, AdminService service, CancellationToken ct) =>
        {
            var errors = AdminValidation.ValidateSettings(request);
            return errors.Count > 0 ? Results.ValidationProblem(errors) : Results.Ok(await service.UpdateSettingsAsync(request, ct));
        });

        // Clients
        admin.MapGet("/clients", async (string? search, AdminService service, CancellationToken ct) =>
            Results.Ok(await service.ListClientsAsync(search, ct)));
    }

    // Enum.TryParse also accepts numbers like "7"; only accept the defined names.
    private static bool TryParse<T>(string? value, out T result) where T : struct, Enum =>
        Enum.TryParse(value, ignoreCase: false, out result) && Enum.IsDefined(result) && !int.TryParse(value, out _);

    private static IResult Validation(string field, string message) =>
        Results.ValidationProblem(new Dictionary<string, string[]> { [field] = [message] });

    private static IResult ToResult<T>(AdminResult<T> result) =>
        result.Error is { } error ? Problem(error) : Results.Ok(result.Value);

    private static IResult Problem(AdminError error)
    {
        var (status, code, title) = error switch
        {
            AdminError.NotFound => (StatusCodes.Status404NotFound, "not_found", "Not found."),
            AdminError.NotStarted => (StatusCodes.Status409Conflict, "not_started", "The session hasn't started yet."),
            AdminError.SlotUnavailable => (StatusCodes.Status409Conflict, "slot_unavailable", "That time is now taken by another booking."),
            _ => (StatusCodes.Status500InternalServerError, "error", "Unexpected error."),
        };
        return Results.Problem(statusCode: status, title: title, extensions: new Dictionary<string, object?> { ["code"] = code });
    }
}
