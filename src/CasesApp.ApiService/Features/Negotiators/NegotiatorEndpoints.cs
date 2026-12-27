namespace CasesApp.ApiService.Features.Negotiators;

public static class NegotiatorEndpoints
{
    public static IEndpointRouteBuilder MapNegotiatorEndpoints(
        this IEndpointRouteBuilder endpoints)
    {
        List.Endpoint.Map(endpoints);
        return endpoints;
    }
}
