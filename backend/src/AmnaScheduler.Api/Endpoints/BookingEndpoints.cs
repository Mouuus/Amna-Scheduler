using System.Security.Claims;
using AmnaScheduler.Api.Auth;
using AmnaScheduler.Api.Bookings;
using AmnaScheduler.Api.Domain;

namespace AmnaScheduler.Api.Endpoints;

public static class BookingEndpoints
{
    public static void MapBookingEndpoints(this IEndpointRouteBuilder app)
    {
        // Booking requires a signed-in account.
        var api = app.MapGroup("/api/bookings").RequireRateLimiting("booking").RequireAuthorization();

        api.MapPost("/", async (CreateBookingRequest request, ClaimsPrincipal user, BookingService bookings, CancellationToken ct) =>
        {
            var errors = BookingValidation.Validate(request);
            if (errors.Count > 0) return Results.ValidationProblem(errors);

            var result = await bookings.CreateAsync(user.UserId(), request, ct);
            return result.Booking is { } b
                ? Results.Created($"/api/bookings/manage/{b.ManageToken}", b)
                : ToProblem(result.Error!.Value);
        }).RequireAuthorization(Policies.Client);

        api.MapGet("/mine", async (ClaimsPrincipal user, BookingService bookings, CancellationToken ct) =>
            Results.Ok(await bookings.ListMineAsync(user.UserId(), ct)));

        var manage = api.MapGroup("/manage/{token}");

        manage.MapGet("/", async (string token, ClaimsPrincipal user, BookingService bookings, CancellationToken ct) =>
            ToResult(await bookings.GetAsync(Actor(user), token, ct)));

        manage.MapPost("/cancel", async (string token, ClaimsPrincipal user, BookingService bookings, CancellationToken ct) =>
            ToResult(await bookings.CancelAsync(Actor(user), token, ct)));

        manage.MapPost("/reschedule", async (string token, RescheduleRequest request, ClaimsPrincipal user, BookingService bookings, CancellationToken ct) =>
            ToResult(await bookings.RescheduleAsync(Actor(user), token, request.StartUtc, ct)));

        manage.MapPost("/payment-reference", async (string token, PaymentReferenceRequest request, ClaimsPrincipal user, BookingService bookings, CancellationToken ct) =>
        {
            var reference = request.Reference?.Trim() ?? "";
            if (reference.Length is 0 or > BookingValidation.MaxReferenceLength)
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["reference"] = [$"Enter 1 to {BookingValidation.MaxReferenceLength} characters."]
                });
            return ToResult(await bookings.SetPaymentReferenceAsync(Actor(user), token, reference, ct));
        });
    }

    private static BookingActor Actor(ClaimsPrincipal user) => new(user.UserId(), user.IsInRole(Roles.Admin));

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
