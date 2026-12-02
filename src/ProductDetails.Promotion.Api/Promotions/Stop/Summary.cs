using FastEndpoints;

namespace ProductDetails.Promotion.Api.Promotions.Stop;

public class Summary : Summary<Endpoint>
{
    public Summary()
    {
        Summary = "Stops a running promotion";
        Description = "Ends the product's current promotion so the scheduler expires it on its next pass.";
        ExampleRequest = new Request("MG-001");
    }
}
