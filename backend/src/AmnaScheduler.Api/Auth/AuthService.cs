using System.Buffers.Text;
using System.Text;
using AmnaScheduler.Api.Bookings;
using AmnaScheduler.Api.Data;
using AmnaScheduler.Api.Domain;
using AmnaScheduler.Api.Email;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace AmnaScheduler.Api.Auth;

public enum AuthError
{
    EmailTaken,
    WeakPassword,
    InvalidCredentials,
    LockedOut,
    EmailNotConfirmed,
    InvalidGoogleToken,
    InvalidLink,
}

public record AuthResult(MeDto? Me, AuthError? Error, string[]? Details = null)
{
    public static AuthResult Ok(MeDto? me) => new(me, null);
    public static AuthResult Fail(AuthError error, string[]? details = null) => new(null, error, details);
}

public class AuthService(
    UserManager<AppUser> users,
    SignInManager<AppUser> signIn,
    AppDbContext db,
    IAppEmailSender email,
    IGoogleTokenValidator google,
    IConfiguration config,
    TimeProvider clock)
{
    public const string GoogleProvider = "Google";

    public async Task<AuthResult> RegisterAsync(RegisterRequest r, CancellationToken ct)
    {
        var emailAddress = r.Email!.Trim();
        var language = ParseLanguage(r.Language);
        if (await users.FindByEmailAsync(emailAddress) is not null) return AuthResult.Fail(AuthError.EmailTaken);

        var user = new AppUser
        {
            UserName = emailAddress,
            Email = emailAddress,
            FullName = r.FullName!.Trim(),
            CreatedAt = clock.GetUtcNow().UtcDateTime,
        };
        var created = await users.CreateAsync(user, r.Password!);
        if (!created.Succeeded)
        {
            return created.Errors.Any(e => e.Code.StartsWith("Duplicate"))
                ? AuthResult.Fail(AuthError.EmailTaken)
                : AuthResult.Fail(AuthError.WeakPassword, created.Errors.Select(e => e.Code).ToArray());
        }

        await users.AddToRoleAsync(user, Roles.Client);
        db.Clients.Add(new Client
        {
            User = user,
            FullName = user.FullName,
            Phone = BookingValidation.NormalizePhone(r.Phone),
            Email = user.Email,
            PreferredLanguage = language,
            CreatedAt = user.CreatedAt,
        });
        await db.SaveChangesAsync(ct);

        await SendConfirmationAsync(user, language, ct);
        return AuthResult.Ok(null);
    }

    public async Task<AuthResult> LoginAsync(LoginRequest r)
    {
        var user = await users.FindByEmailAsync(r.Email?.Trim() ?? "");
        if (user is null) return AuthResult.Fail(AuthError.InvalidCredentials);

        var result = await signIn.PasswordSignInAsync(user, r.Password ?? "", r.Remember, lockoutOnFailure: true);
        if (result.Succeeded) return AuthResult.Ok(await ToMeAsync(user));
        if (result.IsLockedOut) return AuthResult.Fail(AuthError.LockedOut);
        if (result.IsNotAllowed) return AuthResult.Fail(AuthError.EmailNotConfirmed);
        return AuthResult.Fail(AuthError.InvalidCredentials);
    }

    public async Task<AuthResult> GoogleLoginAsync(string idToken, CancellationToken ct)
    {
        var identity = await google.ValidateAsync(idToken);
        if (identity is null || !identity.EmailVerified || string.IsNullOrWhiteSpace(identity.Email))
            return AuthResult.Fail(AuthError.InvalidGoogleToken);

        var user = await users.FindByLoginAsync(GoogleProvider, identity.Subject)
                   ?? await users.FindByEmailAsync(identity.Email);

        if (user is null)
        {
            user = new AppUser
            {
                UserName = identity.Email,
                Email = identity.Email,
                EmailConfirmed = true, // Google has verified it
                FullName = identity.Name ?? identity.Email,
                CreatedAt = clock.GetUtcNow().UtcDateTime,
            };
            var created = await users.CreateAsync(user);
            if (!created.Succeeded) return AuthResult.Fail(AuthError.InvalidGoogleToken);
            await users.AddToRoleAsync(user, Roles.Client);
        }
        else if (!user.EmailConfirmed)
        {
            // Someone may have signed up with this address without owning it. Google proves
            // ownership now, so drop that unverified password before trusting the account.
            if (await users.HasPasswordAsync(user)) await users.RemovePasswordAsync(user);
            user.EmailConfirmed = true;
            await users.UpdateAsync(user);
        }

        var logins = await users.GetLoginsAsync(user);
        if (!logins.Any(l => l.LoginProvider == GoogleProvider))
            await users.AddLoginAsync(user, new UserLoginInfo(GoogleProvider, identity.Subject, "Google"));

        await EnsureClientProfileAsync(user, ct);
        await signIn.SignInAsync(user, isPersistent: true);
        return AuthResult.Ok(await ToMeAsync(user));
    }

    public async Task<AuthResult> ConfirmEmailAsync(int userId, string code)
    {
        var user = await users.FindByIdAsync(userId.ToString());
        if (user is null || DecodeCode(code) is not { } token) return AuthResult.Fail(AuthError.InvalidLink);

        var result = await users.ConfirmEmailAsync(user, token);
        if (!result.Succeeded) return AuthResult.Fail(AuthError.InvalidLink);

        await signIn.SignInAsync(user, isPersistent: true);
        return AuthResult.Ok(await ToMeAsync(user));
    }

    /// <summary>Always "succeeds" so the response never reveals whether an email is registered.</summary>
    public async Task ResendConfirmationAsync(string emailAddress, string? language, CancellationToken ct)
    {
        var user = await users.FindByEmailAsync(emailAddress.Trim());
        if (user is { EmailConfirmed: false }) await SendConfirmationAsync(user, ParseLanguage(language), ct);
    }

    /// <summary>Always "succeeds" so the response never reveals whether an email is registered.</summary>
    public async Task ForgotPasswordAsync(string emailAddress, string? language, CancellationToken ct)
    {
        var user = await users.FindByEmailAsync(emailAddress.Trim());
        if (user is not { EmailConfirmed: true }) return;

        var code = EncodeCode(await users.GeneratePasswordResetTokenAsync(user));
        var lang = ParseLanguage(language);
        var (subject, html) = AuthEmails.ResetPassword(lang, user.FullName, Link(lang, "reset-password", user.Id, code));
        await email.SendAsync(user.Email!, subject, html, ct);
    }

    public async Task<AuthResult> ResetPasswordAsync(ResetPasswordRequest r)
    {
        var user = await users.FindByIdAsync(r.UserId.ToString());
        if (user is null || DecodeCode(r.Code) is not { } token) return AuthResult.Fail(AuthError.InvalidLink);

        var result = await users.ResetPasswordAsync(user, token, r.NewPassword ?? "");
        if (result.Succeeded)
        {
            await users.ResetAccessFailedCountAsync(user);
            await users.SetLockoutEndDateAsync(user, null);
            return AuthResult.Ok(null);
        }
        return result.Errors.Any(e => e.Code == "InvalidToken")
            ? AuthResult.Fail(AuthError.InvalidLink)
            : AuthResult.Fail(AuthError.WeakPassword, result.Errors.Select(e => e.Code).ToArray());
    }

    public async Task<MeDto> UpdateProfileAsync(AppUser user, UpdateProfileRequest r, CancellationToken ct)
    {
        user.FullName = r.FullName!.Trim();
        await users.UpdateAsync(user);

        var client = await EnsureClientProfileAsync(user, ct);
        client.FullName = user.FullName;
        client.Phone = BookingValidation.NormalizePhone(r.Phone);
        client.PreferredLanguage = ParseLanguage(r.Language ?? (client.PreferredLanguage == AppLanguage.En ? "en" : "ar"));
        await db.SaveChangesAsync(ct);
        return await ToMeAsync(user);
    }

    public async Task<MeDto> ToMeAsync(AppUser user)
    {
        var client = await db.Clients.AsNoTracking().FirstOrDefaultAsync(c => c.UserId == user.Id);
        return new MeDto(
            user.Id,
            user.Email ?? "",
            user.FullName,
            client?.Phone ?? "",
            client?.PreferredLanguage == AppLanguage.En ? "en" : "ar",
            [.. await users.GetRolesAsync(user)],
            await users.HasPasswordAsync(user));
    }

    private async Task<Client> EnsureClientProfileAsync(AppUser user, CancellationToken ct)
    {
        var client = await db.Clients.FirstOrDefaultAsync(c => c.UserId == user.Id, ct);
        if (client is not null) return client;

        client = new Client
        {
            UserId = user.Id,
            FullName = user.FullName,
            Email = user.Email,
            CreatedAt = clock.GetUtcNow().UtcDateTime,
        };
        db.Clients.Add(client);
        await db.SaveChangesAsync(ct);
        return client;
    }

    private async Task SendConfirmationAsync(AppUser user, AppLanguage lang, CancellationToken ct)
    {
        var code = EncodeCode(await users.GenerateEmailConfirmationTokenAsync(user));
        var (subject, html) = AuthEmails.ConfirmEmail(lang, user.FullName, Link(lang, "confirm-email", user.Id, code));
        await email.SendAsync(user.Email!, subject, html, ct);
    }

    /// <summary>App:LinkBase is the site root, with {lang} replaced (e.g. https://example.com/{lang}).</summary>
    private string Link(AppLanguage lang, string page, int userId, string code)
    {
        var baseUrl = (config["App:LinkBase"] ?? "http://localhost:4200").Replace("{lang}", lang == AppLanguage.En ? "en" : "ar").TrimEnd('/');
        return $"{baseUrl}/{page}?userId={userId}&code={code}";
    }

    private static AppLanguage ParseLanguage(string? language) => language == "en" ? AppLanguage.En : AppLanguage.Ar;

    // Identity tokens contain '+', '/' and '='; keep them safe inside URLs.
    private static string EncodeCode(string token) => Base64Url.EncodeToString(Encoding.UTF8.GetBytes(token));

    private static string? DecodeCode(string? code)
    {
        if (string.IsNullOrEmpty(code)) return null;
        try { return Encoding.UTF8.GetString(Base64Url.DecodeFromChars(code)); }
        catch (FormatException) { return null; }
    }
}
