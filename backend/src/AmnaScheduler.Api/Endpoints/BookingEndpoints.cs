using AmnaScheduler.Api.Bookings;

namespace AmnaScheduler.Api.Endpoints;

public static class BookingEndpoints
{
    public static void MapBookingEndpoints(this IEndpointRouteBuilder app)
    {
        var api = app.MapGroup("/api/bookings").RequireRateLimiting("booking");

        api.MapPost("/", async (CreateBookingRequest request, BookingService bookings, CancellationToken ct) =>
        {
            var errors = BookingValidation.Validate(request);
            if (errors.Count > 0) return Results.ValidationProblem(errors);

            var result = await bookings.CreateAsync(request, ct);
            return result.Booking is { } b
                ? Results.Created($"/api/bookings/manage/{b.ManageToken}", b)
                : ToProblem(result.Error!.Value);
        });

        var manage = api.MapGroup("/manage/{token}");

        manage.MapGet("/", async (string token, BookingService bookings, CancellationToken ct) =>
            ToResult(await bookings.GetAsync(token, ct)));

        manage.MapPost("/cancel", async (string token, BookingService bookings, CancellationToken ct) =>
            ToResult(await bookings.CancelAsync(token, ct)));

        manage.MapPost("/reschedule", async (string token, RescheduleRequest request, BookingService bookings, CancellationToken ct) =>
            ToResult(await bookings.RescheduleAsync(token, request.StartUtc, ct)));

        manage.MapPost("/payment-reference", async (string token, PaymentReferenceRequest request, BookingService bookings, CancellationToken ct) =>
        {
            var reference = request.Reference?.Trim() ?? "";
            if (reference.Length is 0 or > BookingValidation.MaxReferenceLength)
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["reference"] = [$"Enter 1 to {BookingValidation.MaxReferenceLength} characters."]
                });
            return ToResult(await bookings.SetPaymentReferenceAsync(token, reference, ct));
        });
    }

    private static IResult ToResult(BookingResult result) =>
        result.Booking is { } b ? Results.Ok(b) : ToProblem(result.Error!.Value);

    // The "code" extension lets the frontend show a translated message.
    private static IResult ToProblem(BookingError error) => error switch
    {
        BookingError.NotFound => Problem(StatusCodes.Status404NotFound, "not_found", "Booking not found."),
        BookingError.SlotUnavailable => Problem(StatusCodes.Status409Conflict, "slot_unavailable", "This time is no longer available."),
        BookingError.CancelWindowClosed => Problem(StatusCodes.Status409Conflict, "change_window_closed", "This booking can no longer be changed."),
        BookingError.NotActive => Problem(StatusCodes.Status409Conflict, "not_active", "This booking is not active."),
        BookingError.LimitReached => Problem(StatusCodes.Status409Conflict, "limit_reached", "This client already has the maximum number of upcoming sessions."),
        _ => Results.Problem(statusCode: StatusCodes.Status500InternalServerError),
    };

    private static IResult Problem(int status, string code, string title) =>
        Results.Problem(statusCode: status, title: title, extensions: new Dictionary<string, object?> { ["code"] = code });
}
