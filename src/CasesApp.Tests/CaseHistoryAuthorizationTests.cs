using CasesApp.ApiService.Features.DebtCases;
using CasesApp.ApiService.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using PaymentsApp.ApiService.Infrastructure.Persistence;
using PaymentEndpoints = PaymentsApp.ApiService.Features.Payments.Endpoint;

namespace CasesApp.Tests;

public class CaseHistoryAuthorizationTests
{
    [Test]
    public async Task CaseActivitiesEndpointRequiresCaseReadersPolicy()
    {
        var builder = WebApplication.CreateBuilder();
        builder.Services.AddAuthorization();
        builder.Services.AddScoped<DebtCaseDbContext>(_ => null!);
        builder.Services.AddSingleton(TimeProvider.System);

        await using var app = builder.Build();
        app.MapDebtCaseEndpoints();

        var endpoint = ((IEndpointRouteBuilder)app).DataSources
            .SelectMany(dataSource => dataSource.Endpoints)
            .OfType<RouteEndpoint>()
            .Single(item =>
                item.RoutePattern.RawText == "/api/cases/{caseNumber}/activities");
        var authorizationMetadata = endpoint.Metadata.GetOrderedMetadata<IAuthorizeData>();

        Assert.That(
            authorizationMetadata,
            Has.Some.Property(nameof(IAuthorizeData.Policy)).EqualTo("CaseReaders"));
    }

    [Test]
    public async Task AccountPaymentsEndpointRequiresManagersPolicy()
    {
        var builder = WebApplication.CreateBuilder();
        builder.Services.AddAuthorization();
        builder.Services.AddScoped<PaymentsDbContext>(_ => null!);
        builder.Services.AddSingleton(TimeProvider.System);

        await using var app = builder.Build();
        PaymentEndpoints.Map(app);

        var endpoint = ((IEndpointRouteBuilder)app).DataSources
            .SelectMany(dataSource => dataSource.Endpoints)
            .OfType<RouteEndpoint>()
            .Single(item =>
                item.RoutePattern.RawText == "/api/accounts/{caseId:guid}/payments"
                && item.Metadata.GetMetadata<HttpMethodMetadata>()?
                    .HttpMethods.Contains("GET") == true);
        var authorizationMetadata = endpoint.Metadata.GetOrderedMetadata<IAuthorizeData>();

        Assert.That(
            authorizationMetadata,
            Has.Some.Property(nameof(IAuthorizeData.Policy)).EqualTo("Managers"));
    }
}
