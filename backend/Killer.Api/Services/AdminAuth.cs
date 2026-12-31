using System.Security.Cryptography;
using System.Text;

namespace Killer.Api.Services;

public sealed class AdminAuth(IConfiguration configuration)
{
    private readonly string _pin = configuration["ADMIN_PIN"] ?? "2027";
    private readonly byte[] _secret = Encoding.UTF8.GetBytes(configuration["ADMIN_TOKEN_SECRET"] ?? configuration["ADMIN_PIN"] ?? "change-this-admin-pin");

    public (bool Valid, string? Token, DateTime ExpiresAtUtc) Unlock(string pin)
    {
        var supplied = SHA256.HashData(Encoding.UTF8.GetBytes(pin));
        var expected = SHA256.HashData(Encoding.UTF8.GetBytes(_pin));
        if (!CryptographicOperations.FixedTimeEquals(supplied, expected))
            return (false, null, DateTime.UtcNow);

        var expiry = DateTimeOffset.UtcNow.AddHours(8);
        var payload = $"{expiry.ToUnixTimeSeconds()}:{Convert.ToHexString(RandomNumberGenerator.GetBytes(12))}";
        var payloadBytes = Encoding.UTF8.GetBytes(payload);
        var signature = HMACSHA256.HashData(_secret, payloadBytes);
        return (true, $"{Base64UrlEncode(payloadBytes)}.{Base64UrlEncode(signature)}", expiry.UtcDateTime);
    }

    public bool IsValid(string? token)
    {
        if (string.IsNullOrWhiteSpace(token)) return false;
        var parts = token.Split('.');
        if (parts.Length != 2) return false;
        try
        {
            var payloadBytes = Base64UrlDecode(parts[0]);
            var suppliedSignature = Base64UrlDecode(parts[1]);
            var expectedSignature = HMACSHA256.HashData(_secret, payloadBytes);
            if (!CryptographicOperations.FixedTimeEquals(suppliedSignature, expectedSignature)) return false;
            var payload = Encoding.UTF8.GetString(payloadBytes).Split(':');
            return payload.Length == 2 && long.TryParse(payload[0], out var expiry) && expiry > DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        }
        catch (FormatException)
        {
            return false;
        }
    }

    private static string Base64UrlEncode(byte[] bytes) => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private static byte[] Base64UrlDecode(string value)
    {
        var padded = value.Replace('-', '+').Replace('_', '/');
        padded += new string('=', (4 - padded.Length % 4) % 4);
        return Convert.FromBase64String(padded);
    }
}
