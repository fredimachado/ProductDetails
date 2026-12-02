using FastEndpoints;

namespace ProductDetails.Api.Products.Tags.Assign;

public class Summary : Summary<Endpoint>
{
    public Summary()
    {
        Summary = "Assigns a manual product tag";
        Description = "Assigns New, BestSeller, or Clearance to a product.";
        ExampleRequest = new Request("MG-002", "Clearance");
    }
}
