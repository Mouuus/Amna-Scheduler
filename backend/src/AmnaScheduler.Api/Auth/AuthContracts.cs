using System.Net.Mail;
using System.Security.Claims;
using AmnaScheduler.Api.Bookings;

namespace AmnaScheduler.Api.Auth;

public record RegisterRequest(string? FullName, string? Email, string? Phone, string? Password, string? Language);
public record LoginRequest(string? Email, string? Password, bool Remember = true);
public record GoogleLoginRequest(string? IdToken);
public record ConfirmEmailRequest(int UserId, string? Code);
public record EmailRequest(string? Email, string? Language);
public record ResetPasswordRequest(int UserId, string? Code, string? NewPassword);
public record UpdateProfileRequest(string? FullName, string? Phone, string? Language);

public record MeDto(
    int Id,
    string Email,
    string FullName,
    string Phone,
    string Language,
    string[] Roles,
    bool HasPassword);

public static class AuthValidation
{
    public static Dictionary<string, string[]> Validate(RegisterRequest r)
    {
        var errors = ValidateProfile(r.FullName, r.Phone, r.Language);
        if (string.IsNullOrWhiteSpace(r.Email) || !MailAddress.TryCreate(r.Email.Trim(), out _))
            errors["email"] = ["Email address is not valid."];
        if (string.IsNullOrEmpty(r.Password))
            errors["password"] = ["Password is required."];
        return errors;
    }

    public static Dictionary<string, string[]> ValidateProfile(string? fullName, string? phone, string? language)
    {
        var errors = new Dictionary<string, string[]>();
        var name = fullName?.Trim() ?? "";
        if (name.Length < 2 || name.Length > BookingValidation.MaxNameLength)
            errors["fullName"] = ["Name is required."];
        if (!BookingValidation.IsValidPhone(BookingValidation.NormalizePhone(phone)))
            errors["phone"] = ["Enter an Egyptian mobile number like 01012345678."];
        if (language is not (null or "ar" or "en"))
            errors["language"] = ["Language must be 'ar' or 'en'."];
        return errors;
    }
}

public static class ClaimsPrincipalExtensions
{
    public static int UserId(this ClaimsPrincipal user) =>
        int.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier) ?? throw new InvalidOperationException("Not signed in."));
}
