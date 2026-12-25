using Google.Apis.Auth;

namespace AmnaScheduler.Api.Auth;

public record GoogleIdentity(string Subject, string Email, bool EmailVerified, string? Name);

public interface IGoogleTokenValidator
{
    bool IsConfigured { get; }

    /// <summary>Checks a Google Sign-In ID token (signature, expiry, audience). Null if it isn't valid.</summary>
    Task<GoogleIdentity?> ValidateAsync(string idToken);
}

public class GoogleTokenValidator(IConfiguration config) : IGoogleTokenValidator
{
    private readonly string? _clientId = config["Google:ClientId"];

    public bool IsConfigured => !string.IsNullOrWhiteSpace(_clientId);

    public async Task<GoogleIdentity?> ValidateAsync(string idToken)
    {
        if (!IsConfigured) return null;
        try
        {
            var payload = await GoogleJsonWebSignature.ValidateAsync(idToken,
                new GoogleJsonWebSignature.ValidationSettings { Audience = [_clientId!] });
            return new GoogleIdentity(payload.Subject, payload.Email, payload.EmailVerified, payload.Name);
        }
        catch (InvalidJwtException)
        {
            return null;
        }
    }
}
