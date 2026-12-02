using FastEndpoints;

namespace ProductDetails.Api.Auth.Login;

// JSON body only: a password in the query string would end up in access logs.
public record Request([property: DontBind(Source.QueryParam | Source.RouteParam)] string Password);
