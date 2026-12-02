using FluentAssertions;

namespace ProductDetails.Api.Tests.Auth;

public class AdminTokenIssuerTests
{
    [Fact]
    public void Issue_SetsExpiryOneHourFromNow()
    {
        var token = TestHosts.Issuer(new SettableTimeProvider(TestHosts.IssuedAt)).Issue();

        token.ExpiresAtUtc.Should().Be(TestHosts.IssuedAt.AddHours(1));
    }
}
