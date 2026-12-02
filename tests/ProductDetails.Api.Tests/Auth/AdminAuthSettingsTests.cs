using FluentAssertions;
using ProductDetails.Infrastructure.Auth;

namespace ProductDetails.Api.Tests.Auth;

public class AdminAuthSettingsTests
{
    private static AdminAuthSettings Settings(string? password = TestHosts.Password, string? signingKey = TestHosts.SigningKey) =>
        AdminAuthSettings.FromConfiguration(TestHosts.Config(password, signingKey));

    [Fact]
    public void PasswordMatches_CorrectPassword_ReturnsTrue()
    {
        Settings().PasswordMatches(TestHosts.Password).Should().BeTrue();
    }

    [Fact]
    public void PasswordMatches_WrongPassword_ReturnsFalse()
    {
        Settings().PasswordMatches("wrong password").Should().BeFalse();
    }

    [Fact]
    public void PasswordMatches_PrefixOfPassword_ReturnsFalse()
    {
        Settings().PasswordMatches(TestHosts.Password[..5]).Should().BeFalse();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void PasswordMatches_WhenPasswordUnset_ReturnsFalseForEmptyCandidate(string? password)
    {
        var settings = Settings(password);

        settings.IsLoginEnabled.Should().BeFalse();
        settings.PasswordMatches("").Should().BeFalse();
        settings.PasswordMatches(password ?? "").Should().BeFalse();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("0123456789012345678901234567890")]
    public void FromConfiguration_MissingOrShortSigningKey_Throws(string? signingKey)
    {
        var fromConfiguration = () => Settings(signingKey: signingKey);

        fromConfiguration.Should().Throw<InvalidOperationException>()
                         .WithMessage($"*{AdminAuthSettings.SigningKeyKey}*");
    }

    [Fact]
    public void FromConfiguration_SigningKeyOf32Bytes_Succeeds()
    {
        var fromConfiguration = () => Settings(signingKey: "01234567890123456789012345678901");

        fromConfiguration.Should().NotThrow();
    }
}
