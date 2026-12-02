using FastEndpoints;
using MediatR;
using ProductDetails.Api.Realtime;
using ProductDetails.Domain.Tags;
using ProductDetails.Domain.Tags.Commands;
using ProductDetails.Infrastructure.Auth;

namespace ProductDetails.Api.Products.Tags.Assign;

public class Endpoint(IMediator mediator, IProductsChangedNotifier notifier) : Endpoint<Request>
{
    private readonly IMediator _mediator = mediator;
    private readonly IProductsChangedNotifier _notifier = notifier;

    public override void Configure()
    {
        Post("/products/tags/assign");
        Policies(AuthConstants.AdminPolicy);
    }

    public override async Task HandleAsync(Request request, CancellationToken cancellationToken)
    {
        var category = Enum.Parse<TagCategory>(request.Category);
        await _mediator.Send(new AssignProductTagCommand(request.Stockcode, category), cancellationToken);
        await _notifier.NotifyAsync(cancellationToken);
        await Send.OkAsync(cancellationToken);
    }
}
