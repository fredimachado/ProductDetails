using System.Net.Http.Headers;
using FastEndpoints;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using ProductDetails.Api.Auth.Login;
using ProductDetails.Infrastructure.Auth;

namespace ProductDetails.Api.Tests.Auth;

internal sealed class SettableTimeProvider(DateTimeOffset now) : TimeProvider
{
    public DateTimeOffset Now { get; set; } = now;

    public override DateTimeOffset GetUtcNow() => Now;
}

internal static class TestHosts
{
    public const string SigningKey = "test-signing-key-0123456789abcdef";
    public const string OtherSigningKey = "other-signing-key-0123456789abcdef";
    public const string Password = "correct horse battery staple";

    // Far from the real clock, so a validator that reads the system clock instead of the shared one fails.
    public static readonly DateTimeOffset IssuedAt = new(2030, 1, 1, 0, 0, 0, TimeSpan.Zero);

    public static IConfiguration Config(string? password = Password, string? signingKey = SigningKey) =>
        new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                [AdminAuthSettings.PasswordKey] = password,
                [AdminAuthSettings.SigningKeyKey] = signingKey,
            })
            .Build();

    public static AdminTokenIssuer Issuer(TimeProvider clock, string signingKey = SigningKey) =>
        new(AdminAuthSettings.FromConfiguration(Config(signingKey: signingKey)), clock);

    // AddAdminAuth + one endpoint behind AdminPolicy.
    public static async Task<WebApplication> StartPolicyHostAsync(IConfiguration config, TimeProvider clock)
    {
        var builder = CreateBuilder(config, clock);

        var app = builder.Build();
        app.UseAuthentication();
        app.UseAuthorization();
        app.MapGet("/admin-only", () => "ok").RequireAuthorization(AuthConstants.AdminPolicy);

        await app.StartAsync();
        return app;
    }

    // The real login endpoint, validator and rate limiter, without the other endpoints (and MongoDB).
    public static async Task<WebApplication> StartLoginHostAsync(IConfiguration config, TimeProvider clock)
    {
        var builder = CreateBuilder(config, clock);
        builder.Services.AddLoginRateLimit();
        builder.Services.AddFastEndpoints(o => o.Filter = t => t.Namespace == typeof(Endpoint).Namespace);

        var app = builder.Build();
        app.UseRateLimiter();
        app.UseAuthentication();
        app.UseAuthorization();
        app.UseFastEndpoints();

        await app.StartAsync();
        return app;
    }

    public static async Task<HttpResponseMessage> GetAdminOnlyAsync(this WebApplication app, string? token)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "/admin-only");
        if (token is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        return await app.GetTestClient().SendAsync(request);
    }

    private static WebApplicationBuilder CreateBuilder(IConfiguration config, TimeProvider clock)
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.UseTestServer();

        // Registered before AddAdminAuth, whose TryAdd keeps it.
        builder.Services.AddSingleton(clock);
        builder.Services.AddAdminAuth(config);

        return builder;
    }
}
