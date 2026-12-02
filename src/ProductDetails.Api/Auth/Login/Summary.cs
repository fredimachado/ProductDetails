using FastEndpoints;

namespace ProductDetails.Api.Auth.Login;

public class Summary : Summary<Endpoint>
{
    public Summary()
    {
        Summary = "Logs in as admin";
        Description = "Returns a bearer token valid for one hour on both the Products and Promotion APIs. " +
                      "401 for a wrong password, 503 when ADMIN_PASSWORD is not set (read-only site), " +
                      "429 after 5 attempts in a minute.";
        ExampleRequest = new Request("your-admin-password");
    }
}
