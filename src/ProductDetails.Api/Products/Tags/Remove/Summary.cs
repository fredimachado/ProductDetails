using FastEndpoints;

namespace ProductDetails.Api.Products.Tags.Remove;

public class Summary : Summary<Endpoint>
{
    public Summary()
    {
        Summary = "Removes a manual product tag";
        Description = "Removes New, BestSeller, or Clearance from a product.";
        ExampleRequest = new Request("MG-006", "BestSeller");
    }
}
