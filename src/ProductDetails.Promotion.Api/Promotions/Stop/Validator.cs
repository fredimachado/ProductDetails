using FastEndpoints;
using FluentValidation;

namespace ProductDetails.Promotion.Api.Promotions.Stop;

public class Validator : Validator<Request>
{
    public Validator()
    {
        RuleFor(x => x.Stockcode)
            .NotEmpty()
            .MinimumLength(2)
            .MaximumLength(10);
    }
}
