using FastEndpoints;
using ProductDetails.Infrastructure.Auth;

namespace ProductDetails.Api.Auth.Login;

public class Endpoint(AdminAuthSettings settings, AdminTokenIssuer issuer) : Endpoint<Request, Response>
{
    private readonly AdminAuthSettings _settings = settings;
    private readonly AdminTokenIssuer _issuer = issuer;

    public override void Configure()
    {
        Post("/auth/login");
        AllowAnonymous();
        Options(x => x.RequireRateLimiting(LoginRateLimit.PolicyName));
    }

    // The rate limiter (429) and the validator (400) run before this method.
    public override async Task HandleAsync(Request request, CancellationToken cancellationToken)
    {
        if (!_settings.IsLoginEnabled)
        {
            await Send.ResultAsync(TypedResults.Problem(statusCode: StatusCodes.Status503ServiceUnavailable,
                                                        title: "Admin login is disabled"));
            return;
        }

        if (!_settings.PasswordMatches(request.Password))
        {
            await Send.UnauthorizedAsync(cancellationToken);
            return;
        }

        var token = _issuer.Issue();

        await Send.OkAsync(new Response(token.Token, token.ExpiresAtUtc), cancellationToken);
    }
}
