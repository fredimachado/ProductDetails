using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.IdentityModel.Tokens;

namespace ProductDetails.Infrastructure.Auth;

public static class AdminAuthExtensions
{
    public static IServiceCollection AddAdminAuth(this IServiceCollection services, IConfiguration configuration)
    {
        var settings = AdminAuthSettings.FromConfiguration(configuration);

        services.AddSingleton(settings);
        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton<AdminTokenIssuer>();

        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
                .AddJwtBearer(options =>
                {
                    options.MapInboundClaims = false;
                    options.TokenValidationParameters = new TokenValidationParameters
                    {
                        ValidIssuer = AdminAuthSettings.Issuer,
                        ValidAudience = AdminAuthSettings.Audience,
                        IssuerSigningKey = settings.SigningKey,
                        RoleClaimType = "role",
                        NameClaimType = "sub",
                        ClockSkew = TimeSpan.Zero,
                    };
                });

        // The bearer handler ignores JwtBearerOptions.TimeProvider for exp/nbf, and
        // TokenValidationParameters.TimeProvider is internal (IdentityModel 8.19), so check the lifetime here
        // against the clock the issuer uses.
        services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
                .Configure<TimeProvider>((options, timeProvider) =>
                    options.TokenValidationParameters.LifetimeValidator = (notBefore, expires, _, parameters) =>
                    {
                        var now = timeProvider.GetUtcNow().UtcDateTime;
                        return expires is not null
                            && now - parameters.ClockSkew <= expires
                            && (notBefore is null || notBefore <= now + parameters.ClockSkew);
                    });

        // While ADMIN_PASSWORD is unset no token passes, even one issued before it was removed.
        services.AddAuthorization(options =>
            options.AddPolicy(
                AuthConstants.AdminPolicy,
                p => p.RequireRole(AuthConstants.AdminRole)
                      .RequireClaim(AuthConstants.AdminIdClaim)
                      .RequireAssertion(_ => settings.IsLoginEnabled)));

        return services;
    }
}
