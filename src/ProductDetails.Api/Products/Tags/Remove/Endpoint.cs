using FastEndpoints;
using MediatR;
using ProductDetails.Domain.Tags;
using ProductDetails.Domain.Tags.Commands;
using ProductDetails.Infrastructure.Auth;

namespace ProductDetails.Api.Products.Tags.Remove;

public class Endpoint(IMediator mediator) : Endpoint<Request>
{
    private readonly IMediator _mediator = mediator;

    public override void Configure()
    {
        Post("/products/tags/remove");
        Policies(AuthConstants.AdminPolicy);
    }

    public override async Task HandleAsync(Request request, CancellationToken cancellationToken)
    {
        var category = Enum.Parse<TagCategory>(request.Category);
        await _mediator.Send(new RemoveProductTagCommand(request.Stockcode, category), cancellationToken);
        await Send.OkAsync(cancellationToken);
    }
}
