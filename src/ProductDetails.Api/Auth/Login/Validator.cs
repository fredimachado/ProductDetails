using FastEndpoints;
using FluentValidation;

namespace ProductDetails.Api.Auth.Login;

public class Validator : Validator<Request>
{
    public Validator()
    {
        RuleFor(x => x.Password)
            .NotEmpty()
            .MaximumLength(200);
    }
}
