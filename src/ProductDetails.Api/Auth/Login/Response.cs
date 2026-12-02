namespace ProductDetails.Api.Auth.Login;

public record Response(string Token, DateTimeOffset ExpiresAtUtc);
