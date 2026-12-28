namespace CasesApp.ApiService.Features.Dialer;

public static class DialerEndpoints
{
    public static IEndpointRouteBuilder MapDialerEndpoints(
        this IEndpointRouteBuilder endpoints)
    {
        Endpoint.Map(endpoints);
        return endpoints;
    }
}
