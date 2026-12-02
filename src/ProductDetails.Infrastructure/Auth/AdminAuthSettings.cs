using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Configuration;
using Microsoft.IdentityModel.Tokens;

namespace ProductDetails.Infrastructure.Auth;

// Parsed once from configuration at startup. Password unset => login disabled (read-only site).
public sealed class AdminAuthSettings
{
    public const string PasswordKey = "ADMIN_PASSWORD";
    public const string SigningKeyKey = "ADMIN_JWT_SIGNING_KEY";
    public const string Issuer = "productdetails";
    public const string Audience = "productdetails-admin";
    public static readonly TimeSpan TokenLifetime = TimeSpan.FromHours(1);

    // HS256 needs a key of at least 256 bits.
    private const int MinSigningKeyBytes = 32;

    private readonly byte[]? _passwordHash;

    private AdminAuthSettings(SymmetricSecurityKey signingKey, byte[]? passwordHash)
    {
        SigningKey = signingKey;
        _passwordHash = passwordHash;
    }

    public SymmetricSecurityKey SigningKey { get; }

    public bool IsLoginEnabled => _passwordHash is not null;

    // Both APIs read both keys: the Promotion API needs the password too, to know whether admin access is enabled.
    public static AdminAuthSettings FromConfiguration(IConfiguration configuration)
    {
        var signingKey = Encoding.UTF8.GetBytes(configuration[SigningKeyKey] ?? "");
        if (signingKey.Length < MinSigningKeyBytes)
        {
            // Fail fast: without a key no admin token can be issued or validated.
            throw new InvalidOperationException($"{SigningKeyKey} must be set to at least {MinSigningKeyBytes} UTF-8 bytes.");
        }

        var password = configuration[PasswordKey];
        var passwordHash = string.IsNullOrWhiteSpace(password) ? null : Hash(password);

        return new AdminAuthSettings(new SymmetricSecurityKey(signingKey), passwordHash);
    }

    // Constant time over fixed-length digests; false when login is disabled, whatever the candidate.
    public bool PasswordMatches(string candidate)
    {
        if (_passwordHash is null)
        {
            return false;
        }

        return CryptographicOperations.FixedTimeEquals(Hash(candidate ?? ""), _passwordHash);
    }

    private static byte[] Hash(string value) => SHA256.HashData(Encoding.UTF8.GetBytes(value));
}
