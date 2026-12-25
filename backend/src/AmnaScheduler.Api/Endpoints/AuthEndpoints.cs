using AmnaScheduler.Api.Auth;
using AmnaScheduler.Api.Domain;
using Microsoft.AspNetCore.Identity;

namespace AmnaScheduler.Api.Endpoints;

public static class AuthEndpoints
{
    public static void MapAuthEndpoints(this IEndpointRouteBuilder app)
    {
        var auth = app.MapGroup("/api/auth").RequireRateLimiting("auth");

        auth.MapPost("/register", async (RegisterRequest request, AuthService service, CancellationToken ct) =>
        {
            var errors = AuthValidation.Validate(request);
            if (errors.Count > 0) return Results.ValidationProblem(errors);
            return ToResult(await service.RegisterAsync(request, ct), Results.Accepted());
        });

        auth.MapPost("/login", async (LoginRequest request, AuthService service) =>
            ToResult(await service.LoginAsync(request)));

        auth.MapPost("/google", async (GoogleLoginRequest request, AuthService service, CancellationToken ct) =>
            string.IsNullOrWhiteSpace(request.IdToken)
                ? ToProblem(AuthError.InvalidGoogleToken)
                : ToResult(await service.GoogleLoginAsync(request.IdToken, ct)));

        auth.MapPost("/logout", async (SignInManager<AppUser> signIn) =>
        {
            await signIn.SignOutAsync();
            return Results.NoContent();
        });

        auth.MapPost("/confirm-email", async (ConfirmEmailRequest request, AuthService service) =>
            ToResult(await service.ConfirmEmailAsync(request.UserId, request.Code ?? "")));

        auth.MapPost("/resend-confirmation", async (EmailRequest request, AuthService service, CancellationToken ct) =>
        {
            await service.ResendConfirmationAsync(request.Email ?? "", request.Language, ct);
            return Results.Accepted();
        });

        auth.MapPost("/forgot-password", async (EmailRequest request, AuthService service, CancellationToken ct) =>
        {
            await service.ForgotPasswordAsync(request.Email ?? "", request.Language, ct);
            return Results.Accepted();
        });

        auth.MapPost("/reset-password", async (ResetPasswordRequest request, AuthService service) =>
            ToResult(await service.ResetPasswordAsync(request), Results.NoContent()));

        // Signed-in user's own account.
        var me = auth.MapGroup("/me").RequireAuthorization();

        me.MapGet("/", async (HttpContext http, UserManager<AppUser> users, AuthService service) =>
            await users.GetUserAsync(http.User) is { } user ? Results.Ok(await service.ToMeAsync(user)) : Results.Unauthorized());

        me.MapPut("/profile", async (UpdateProfileRequest request, HttpContext http, UserManager<AppUser> users, AuthService service, CancellationToken ct) =>
        {
            var errors = AuthValidation.ValidateProfile(request.FullName, request.Phone, request.Language);
            if (errors.Count > 0) return Results.ValidationProblem(errors);
            return await users.GetUserAsync(http.User) is { } user
                ? Results.Ok(await service.UpdateProfileAsync(user, request, ct))
                : Results.Unauthorized();
        });
    }

    private static IResult ToResult(AuthResult result, IResult? okWithoutBody = null) =>
        result.Error is { } error ? ToProblem(error, result.Details)
        : result.Me is { } me ? Results.Ok(me)
        : okWithoutBody ?? Results.NoContent();

    // The "code" extension lets the frontend show a translated message.
    private static IResult ToProblem(AuthError error, string[]? details = null)
    {
        var (status, code, title) = error switch
        {
            AuthError.EmailTaken => (StatusCodes.Status409Conflict, "email_taken", "An account with this email already exists."),
            AuthError.WeakPassword => (StatusCodes.Status400BadRequest, "weak_password", "Password does not meet the requirements."),
            AuthError.InvalidCredentials => (StatusCodes.Status401Unauthorized, "invalid_credentials", "Email or password is incorrect."),
            AuthError.LockedOut => (StatusCodes.Status423Locked, "locked_out", "Too many failed attempts. Try again later."),
            AuthError.EmailNotConfirmed => (StatusCodes.Status403Forbidden, "email_not_confirmed", "Please confirm your email first."),
            AuthError.InvalidGoogleToken => (StatusCodes.Status401Unauthorized, "invalid_google_token", "Google sign-in failed."),
            AuthError.InvalidLink => (StatusCodes.Status400BadRequest, "invalid_link", "This link is invalid or has expired."),
            _ => (StatusCodes.Status500InternalServerError, "error", "Unexpected error."),
        };
        var extensions = new Dictionary<string, object?> { ["code"] = code };
        if (details is { Length: > 0 }) extensions["details"] = details;
        return Results.Problem(statusCode: status, title: title, extensions: extensions);
    }
}
