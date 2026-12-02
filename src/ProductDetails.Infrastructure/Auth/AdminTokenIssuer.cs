using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace ProductDetails.Infrastructure.Auth;

public sealed record AdminToken(string Token, DateTimeOffset ExpiresAtUtc);

public sealed class AdminTokenIssuer(AdminAuthSettings settings, TimeProvider timeProvider)
{
    private readonly JsonWebTokenHandler _handler = new();

    public AdminToken Issue()
    {
        var now = timeProvider.GetUtcNow();
        var expiresAt = now + AdminAuthSettings.TokenLifetime;

        var token = _handler.CreateToken(new SecurityTokenDescriptor
        {
            Issuer = AdminAuthSettings.Issuer,
            Audience = AdminAuthSettings.Audience,
            Claims = new Dictionary<string, object>
            {
                ["sub"] = "admin",
                ["role"] = AuthConstants.AdminRole,
                [AuthConstants.AdminIdClaim] = "admin",
            },
            IssuedAt = now.UtcDateTime,
            NotBefore = now.UtcDateTime,
            Expires = expiresAt.UtcDateTime,
            SigningCredentials = new SigningCredentials(settings.SigningKey, SecurityAlgorithms.HmacSha256),
        });

        return new AdminToken(token, expiresAt);
    }
}
