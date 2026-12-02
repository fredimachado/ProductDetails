using FastEndpoints;
using FluentValidation;
using ProductDetails.Domain.Tags;

namespace ProductDetails.Api.Products.Tags;

public class Validator : Validator<Request>
{
    public Validator()
    {
        RuleFor(request => request.Stockcode)
            .NotEmpty();

        RuleFor(request => request.Category)
            .Must(category => ProductTag.ManualCategories.Any(allowed => allowed.ToString() == category))
            .WithMessage("Category must be one of New, BestSeller, Clearance.");
    }
}
