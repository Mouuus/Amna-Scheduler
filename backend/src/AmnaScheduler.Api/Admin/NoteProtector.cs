using System.Security.Cryptography;
using System.Text;

namespace AmnaScheduler.Api.Admin;

/// <summary>
/// Encrypts the coach's private notes (AES-256-GCM) with a key that lives outside the database
/// (config "Encryption:NotesKey", 32 bytes as base64), so a leaked database dump doesn't expose them.
/// Stored format: "v1:" + base64(nonce | ciphertext | tag).
/// </summary>
public class NoteProtector
{
    private const string Prefix = "v1:";
    private const int NonceSize = 12;
    private const int TagSize = 16;
    private readonly byte[] _key;

    public NoteProtector(IConfiguration config)
    {
        var configured = config["Encryption:NotesKey"];
        if (string.IsNullOrWhiteSpace(configured))
            throw new InvalidOperationException(
                "Encryption:NotesKey is not set. Use 32 random bytes as base64, e.g. from: openssl rand -base64 32");
        _key = Convert.FromBase64String(configured);
        if (_key.Length != 32) throw new InvalidOperationException("Encryption:NotesKey must be 32 bytes (base64).");
    }

    public string? Protect(string? plain)
    {
        if (string.IsNullOrEmpty(plain)) return null;
        var data = Encoding.UTF8.GetBytes(plain);
        var output = new byte[NonceSize + data.Length + TagSize];
        var nonce = output.AsSpan(0, NonceSize);
        RandomNumberGenerator.Fill(nonce);
        using var aes = new AesGcm(_key, TagSize);
        aes.Encrypt(nonce, data, output.AsSpan(NonceSize, data.Length), output.AsSpan(NonceSize + data.Length));
        return Prefix + Convert.ToBase64String(output);
    }

    public string? Unprotect(string? stored)
    {
        if (string.IsNullOrEmpty(stored)) return null;
        if (!stored.StartsWith(Prefix)) return stored; // written before encryption existed
        var input = Convert.FromBase64String(stored[Prefix.Length..]);
        var length = input.Length - NonceSize - TagSize;
        var plain = new byte[length];
        using var aes = new AesGcm(_key, TagSize);
        aes.Decrypt(input.AsSpan(0, NonceSize), input.AsSpan(NonceSize, length), input.AsSpan(NonceSize + length), plain);
        return Encoding.UTF8.GetString(plain);
    }
}
