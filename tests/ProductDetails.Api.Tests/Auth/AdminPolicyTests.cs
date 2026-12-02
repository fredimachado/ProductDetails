using System.Net;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using ProductDetails.Infrastructure.Auth;

namespace ProductDetails.Api.Tests.Auth;

public class AdminPolicyTests
{
    private readonly SettableTimeProvider _clock = new(TestHosts.IssuedAt);

    [Fact]
    public async Task IssuedToken_IsAcceptedByAdminPolicy()
    {
        await using var app = await TestHosts.StartPolicyHostAsync(TestHosts.Config(), _clock);
        var token = app.Services.GetRequiredService<AdminTokenIssuer>().Issue();

        var response = await app.GetAdminOnlyAsync(token.Token);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task TokenSignedWithAnotherKey_IsRejected()
    {
        await using var app = await TestHosts.StartPolicyHostAsync(TestHosts.Config(), _clock);
        var token = TestHosts.Issuer(_clock, TestHosts.OtherSigningKey).Issue();

        var response = await app.GetAdminOnlyAsync(token.Token);

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Token_OneSecondAfterExpiry_IsRejected()
    {
        await using var app = await TestHosts.StartPolicyHostAsync(TestHosts.Config(), _clock);
        var token = TestHosts.Issuer(_clock).Issue();

        _clock.Now = TestHosts.IssuedAt + AdminAuthSettings.TokenLifetime - TimeSpan.FromSeconds(1);
        var beforeExpiry = await app.GetAdminOnlyAsync(token.Token);

        _clock.Now = TestHosts.IssuedAt + AdminAuthSettings.TokenLifetime + TimeSpan.FromSeconds(1);
        var afterExpiry = await app.GetAdminOnlyAsync(token.Token);

        beforeExpiry.StatusCode.Should().Be(HttpStatusCode.OK);
        afterExpiry.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Token_IsRejected_WhenLoginDisabled()
    {
        var token = TestHosts.Issuer(_clock).Issue();
        await using var app = await TestHosts.StartPolicyHostAsync(TestHosts.Config(password: null), _clock);

        var response = await app.GetAdminOnlyAsync(token.Token);

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task NoToken_IsRejected()
    {
        await using var app = await TestHosts.StartPolicyHostAsync(TestHosts.Config(), _clock);

        var response = await app.GetAdminOnlyAsync(token: null);

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }
}
