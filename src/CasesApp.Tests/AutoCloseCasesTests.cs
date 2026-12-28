using CasesApp.ApiService.Domain;
using CasesApp.ApiService.Features.DebtCases.AutoClose;
using CasesApp.ApiService.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using PaymentsApp.ApiService.Features.Accounts;
using PaymentsApp.ApiService.Infrastructure.Persistence;
using System.Text;

namespace CasesApp.Tests;

public class AutoCloseCasesTests
{
    [Test]
    public async Task ClosesCasesAfterThirtyDaysEvenWhenPaymentsApiFailsAndOnlyChecksActiveCases()
    {
        var now = new DateTimeOffset(2026, 12, 28, 12, 0, 0, TimeSpan.Zero);
        var overdueCase = CreateCase(activatedAt: now.AddDays(-30));
        var activeCase = CreateCase(activatedAt: now.AddDays(-2));
        var draftCase = CreateCase();
        await using var dbContext = CreateDbContext();
        dbContext.DebtCases.AddRange(overdueCase, activeCase, draftCase);
        await dbContext.SaveChangesAsync();
        var payments = new TestPaymentBalanceClient(
            _ => throw new HttpRequestException("Payments API is unavailable."));
        var service = CreateService(dbContext, payments, now);

        await service.ProcessAsync(CancellationToken.None);

        Assert.That(overdueCase.LifecycleStatus, Is.EqualTo(DebtCaseLifecycleStatus.Closed));
        Assert.That(overdueCase.ClosedAt, Is.EqualTo(now));
        Assert.That(
            overdueCase.ClosureReason,
            Is.EqualTo(DebtCaseClosureReason.ActivationPeriodElapsed));
        Assert.That(activeCase.LifecycleStatus, Is.EqualTo(DebtCaseLifecycleStatus.Active));
        Assert.That(draftCase.LifecycleStatus, Is.EqualTo(DebtCaseLifecycleStatus.Draft));
        Assert.That(payments.RequestedCaseIds, Is.EqualTo(new[] { activeCase.Id }));
    }

    [Test]
    public async Task ClosesWhenPrincipalAndInterestAreZeroEvenIfCostsRemain()
    {
        var now = new DateTimeOffset(2026, 12, 28, 12, 0, 0, TimeSpan.Zero);
        var debtCase = CreateCase(activatedAt: now.AddDays(-1));
        await using var dbContext = CreateDbContext();
        dbContext.DebtCases.Add(debtCase);
        await dbContext.SaveChangesAsync();
        var payments = new TestPaymentBalanceClient(
            _ => new PaymentAccountBalance(0, 0, CostsRemaining: 150));
        var service = CreateService(dbContext, payments, now);

        await service.ProcessAsync(CancellationToken.None);

        Assert.That(debtCase.LifecycleStatus, Is.EqualTo(DebtCaseLifecycleStatus.Closed));
        Assert.That(debtCase.ClosedAt, Is.EqualTo(now));
        Assert.That(
            debtCase.ClosureReason,
            Is.EqualTo(DebtCaseClosureReason.PaidPrincipalAndInterest));
    }

    [Test]
    public async Task ProcessingAnAlreadyClosedCaseDoesNotChangeItsClosureHistory()
    {
        var now = new DateTimeOffset(2026, 12, 28, 12, 0, 0, TimeSpan.Zero);
        var debtCase = CreateCase(activatedAt: now.AddDays(-1));
        Assert.That(
            debtCase.Close(DebtCaseClosureReason.PaidPrincipalAndInterest, now.AddMinutes(-1)),
            Is.True);
        await using var dbContext = CreateDbContext();
        dbContext.DebtCases.Add(debtCase);
        await dbContext.SaveChangesAsync();
        var payments = new TestPaymentBalanceClient(
            _ => new PaymentAccountBalance(0, 0));
        var service = CreateService(dbContext, payments, now);

        await service.ProcessAsync(CancellationToken.None);

        Assert.That(debtCase.ClosedAt, Is.EqualTo(now.AddMinutes(-1)));
        Assert.That(
            debtCase.ClosureReason,
            Is.EqualTo(DebtCaseClosureReason.PaidPrincipalAndInterest));
        Assert.That(payments.RequestedCaseIds, Is.Empty);
    }

    [Test]
    public async Task PaymentsApiFailureLeavesCaseActiveAndRetriesOnTheNextRun()
    {
        var now = new DateTimeOffset(2026, 12, 28, 12, 0, 0, TimeSpan.Zero);
        var debtCase = CreateCase(activatedAt: now.AddDays(-1));
        await using var dbContext = CreateDbContext();
        dbContext.DebtCases.Add(debtCase);
        await dbContext.SaveChangesAsync();
        var payments = new TestPaymentBalanceClient(
            _ => throw new HttpRequestException("Payments API is unavailable."));
        var service = CreateService(dbContext, payments, now);

        await service.ProcessAsync(CancellationToken.None);
        await service.ProcessAsync(CancellationToken.None);

        Assert.That(debtCase.LifecycleStatus, Is.EqualTo(DebtCaseLifecycleStatus.Active));
        Assert.That(debtCase.ClosedAt, Is.Null);
        Assert.That(payments.RequestedCaseIds, Has.Count.EqualTo(2));
    }

    [Test]
    public async Task PaymentsBalanceClientAuthenticatesAndReadsTheCaseBalance()
    {
        var caseId = Guid.NewGuid();
        var handler = new CapturingHttpMessageHandler(async (request, cancellationToken) =>
        {
            if (request.RequestUri!.AbsolutePath.EndsWith("/token", StringComparison.Ordinal))
            {
                Assert.That(request.Method, Is.EqualTo(HttpMethod.Post));
                var form = await request.Content!.ReadAsStringAsync(cancellationToken);
                Assert.That(form, Does.Contain("grant_type=client_credentials"));
                Assert.That(form, Does.Contain("client_id=cases-api-auto-close"));
                Assert.That(form, Does.Contain("client_secret=not-a-real-secret"));
                return JsonResponse("""{"access_token":"fake-token","expires_in":3600}""");
            }

            Assert.That(request.Method, Is.EqualTo(HttpMethod.Get));
            Assert.That(
                request.RequestUri.AbsolutePath,
                Is.EqualTo($"/api/accounts/{caseId}/balance"));
            Assert.That(request.Headers.Authorization?.Scheme, Is.EqualTo("Bearer"));
            Assert.That(request.Headers.Authorization?.Parameter, Is.EqualTo("fake-token"));
            return JsonResponse(
                """{"caseId":"00000000-0000-0000-0000-000000000000","currency":"PLN","interestType":"None","interestRate":0,"principal":{"original":100,"paid":100,"remaining":0},"interest":{"accrued":20,"paid":20,"remaining":0},"costsRemaining":25,"totalRemaining":25,"totalOriginal":130,"totalPaid":120}""");
        });
        using var httpClient = new HttpClient(handler);
        var client = new PaymentsBalanceClient(
            httpClient,
            Options.Create(new PaymentsBalanceOptions
            {
                BaseAddress = "https://payments.example",
                KeycloakBackchannelBaseAddress = "https://keycloak.example",
                KeycloakRealm = "cases",
                ClientId = "cases-api-auto-close",
                ClientSecret = "not-a-real-secret"
            }),
            TimeProvider.System);

        var balance = await client.GetBalanceAsync(caseId, CancellationToken.None);

        Assert.That(balance.PrincipalRemaining, Is.Zero);
        Assert.That(balance.InterestRemaining, Is.Zero);
        Assert.That(balance.CostsRemaining, Is.EqualTo(25));
        Assert.That(balance.Currency, Is.EqualTo("PLN"));
        Assert.That(balance.TotalOriginal, Is.EqualTo(130));
        Assert.That(balance.TotalPaid, Is.EqualTo(120));
        Assert.That(balance.TotalRemaining, Is.EqualTo(25));
    }

    [Test]
    public async Task PaymentsBalanceReaderCannotCreateAccounts()
    {
        var builder = WebApplication.CreateBuilder();
        builder.Services.AddAuthorization();
        builder.Services.AddScoped<PaymentsDbContext>(_ => null!);
        builder.Services.AddSingleton(TimeProvider.System);

        await using var app = builder.Build();
        Endpoint.Map(app);

        var endpoints = ((IEndpointRouteBuilder)app).DataSources
            .SelectMany(dataSource => dataSource.Endpoints)
            .OfType<RouteEndpoint>();
        var balanceEndpoint = endpoints.Single(endpoint =>
            endpoint.RoutePattern.RawText == "/api/accounts/{caseId:guid}/balance");
        var createEndpoint = endpoints.Single(endpoint =>
            endpoint.RoutePattern.RawText == "/api/accounts");

        Assert.That(
            balanceEndpoint.Metadata.GetOrderedMetadata<IAuthorizeData>(),
            Has.Some.Property(nameof(IAuthorizeData.Policy)).EqualTo("BalanceReaders"));
        Assert.That(
            createEndpoint.Metadata.GetOrderedMetadata<IAuthorizeData>(),
            Has.Some.Property(nameof(IAuthorizeData.Policy)).EqualTo("Managers"));
    }

    private static DebtCase CreateCase(DateTimeOffset? activatedAt = null)
    {
        var debtCase = DebtCase.Create(
            Guid.NewGuid(),
            Guid.NewGuid(),
            $"external-{Guid.NewGuid():N}",
            $"document-{Guid.NewGuid():N}",
            new DateOnly(2026, 1, 1),
            new DateOnly(2026, 2, 1),
            new Debtor("Test Debtor", "1234567890", []));

        if (activatedAt is not null)
        {
            debtCase.Activate(activatedAt.Value);
        }

        return debtCase;
    }

    private static DebtCaseDbContext CreateDbContext()
    {
        var options = new DbContextOptionsBuilder<DebtCaseDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        return new DebtCaseDbContext(options);
    }

    private static AutoCloseCasesService CreateService(
        DebtCaseDbContext dbContext,
        IPaymentBalanceClient payments,
        DateTimeOffset now) =>
        new(
            dbContext,
            payments,
            new FixedTimeProvider(now),
            NullLogger<AutoCloseCasesService>.Instance);

    private sealed class TestPaymentBalanceClient(
        Func<Guid, PaymentAccountBalance> getBalance) : IPaymentBalanceClient
    {
        public List<Guid> RequestedCaseIds { get; } = [];

        public Task<PaymentAccountBalance> GetBalanceAsync(
            Guid caseId,
            CancellationToken cancellationToken)
        {
            RequestedCaseIds.Add(caseId);
            return Task.FromResult(getBalance(caseId));
        }
    }

    private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private static HttpResponseMessage JsonResponse(string json) =>
        new(HttpStatusCode.OK)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json")
        };

    private sealed class CapturingHttpMessageHandler(
        Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> sendAsync)
        : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken) =>
            sendAsync(request, cancellationToken);
    }
}
