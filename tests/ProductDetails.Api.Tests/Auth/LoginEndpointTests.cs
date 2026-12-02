using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;

namespace ProductDetails.Api.Tests.Auth;

public class LoginEndpointTests
{
    private readonly SettableTimeProvider _clock = new(TestHosts.IssuedAt);

    private static Task<HttpResponseMessage> LoginAsync(WebApplication app, string password, string url = "/auth/login") =>
        app.GetTestClient().PostAsJsonAsync(url, new { password });

    [Fact]
    public async Task Login_CorrectPassword_ReturnsTokenAcceptedByPolicy()
    {
        await using var loginHost = await TestHosts.StartLoginHostAsync(TestHosts.Config(), _clock);
        await using var policyHost = await TestHosts.StartPolicyHostAsync(TestHosts.Config(), _clock);

        var response = await LoginAsync(loginHost, TestHosts.Password);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var token = body.RootElement.GetProperty("token").GetString();
        body.RootElement.GetProperty("expiresAtUtc").GetDateTimeOffset().Should().Be(TestHosts.IssuedAt.AddHours(1));
        (await policyHost.GetAdminOnlyAsync(token)).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Login_WrongPassword_Returns401()
    {
        await using var app = await TestHosts.StartLoginHostAsync(TestHosts.Config(), _clock);

        var response = await LoginAsync(app, "wrong password");

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await response.Content.ReadAsStringAsync()).Should().NotContain("token");
    }

    [Fact]
    public async Task Login_PasswordInQueryOnly_IsRejected()
    {
        await using var app = await TestHosts.StartLoginHostAsync(TestHosts.Config(), _clock);

        var response = await LoginAsync(app, "x", $"/auth/login?password={Uri.EscapeDataString(TestHosts.Password)}");

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Login_WhenDisabled_Returns503()
    {
        await using var app = await TestHosts.StartLoginHostAsync(TestHosts.Config(password: null), _clock);

        var response = await LoginAsync(app, "anything");

        response.StatusCode.Should().Be(HttpStatusCode.ServiceUnavailable);
    }

    [Theory]
    [InlineData(TestHosts.Password, 0)]
    [InlineData(null, 0)]
    [InlineData(TestHosts.Password, 201)]
    [InlineData(null, 201)]
    public async Task Login_EmptyOrOversizedPassword_Returns400_EvenWhenDisabled(string? configuredPassword, int sentLength)
    {
        await using var app = await TestHosts.StartLoginHostAsync(TestHosts.Config(password: configuredPassword), _clock);

        var response = await LoginAsync(app, new string('x', sentLength));

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Login_EmptyPasswordAfterRateLimit_Returns429()
    {
        await using var app = await TestHosts.StartLoginHostAsync(TestHosts.Config(), _clock);

        for (var attempt = 1; attempt <= 5; attempt++)
        {
            (await LoginAsync(app, "wrong password")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        }
        var sixth = await LoginAsync(app, "");

        sixth.StatusCode.Should().Be(HttpStatusCode.TooManyRequests);
    }

    [Fact]
    public async Task Login_SixthAttemptInWindow_Returns429()
    {
        await using var app = await TestHosts.StartLoginHostAsync(TestHosts.Config(), _clock);

        for (var attempt = 1; attempt <= 5; attempt++)
        {
            (await LoginAsync(app, "wrong password")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        }
        var sixth = await LoginAsync(app, TestHosts.Password);

        sixth.StatusCode.Should().Be(HttpStatusCode.TooManyRequests);
    }
}
