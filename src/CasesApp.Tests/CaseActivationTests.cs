using CasesApp.ApiService.Features.DebtCases;
using CasesApp.ApiService.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;

namespace CasesApp.Tests;

public class CaseActivationTests
{
    [Test]
    public async Task ActivationEndpointRequiresManagersPolicy()
    {
        var builder = WebApplication.CreateBuilder();
        builder.Services.AddAuthorization();
        builder.Services.AddScoped<DebtCaseDbContext>(_ => null!);
        builder.Services.AddSingleton(TimeProvider.System);

        await using var app = builder.Build();
        app.MapDebtCaseEndpoints();

        var activationEndpoint = ((IEndpointRouteBuilder)app).DataSources
            .SelectMany(dataSource => dataSource.Endpoints)
            .OfType<RouteEndpoint>()
            .Single(endpoint =>
                endpoint.RoutePattern.RawText == "/api/cases/commands/activate");
        var authorizationMetadata =
            activationEndpoint.Metadata.GetOrderedMetadata<IAuthorizeData>();

        Assert.That(
            authorizationMetadata,
            Has.Some.Property(nameof(IAuthorizeData.Policy)).EqualTo("Managers"));
    }
}
