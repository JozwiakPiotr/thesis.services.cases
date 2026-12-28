using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using PaymentsApp.ApiService.Domain;
using PaymentsApp.ApiService.Features.CollectionEffectiveness;
using PaymentsApp.ApiService.Infrastructure.Persistence;
using PaymentsApp.ApiService.Infrastructure.Keycloak;

namespace CasesApp.Tests;

public sealed class CollectionEffectivenessReportTests
{
    [Test]
    public void CreateReport_aggregates_debt_and_payments_separately_by_currency()
    {
        var report = Endpoint.CreateReport(
            new DateOnly(2026, 1, 1),
            new DateOnly(2026, 12, 31),
            [
                new CurrencyAccountAggregate("PLN", 2, 1500m),
                new CurrencyAccountAggregate("EUR", 1, 500m)
            ],
            [
                new CurrencyPaymentAggregate("PLN", 1, 350m),
                new CurrencyPaymentAggregate("EUR", 1, 100m)
            ],
            new DateTimeOffset(2026, 12, 31, 23, 0, 0, TimeSpan.Zero));

        Assert.Multiple(() =>
        {
            Assert.That(report.Currencies.Select(item => item.Currency),
                Is.EqualTo(new[] { "EUR", "PLN" }));
            Assert.That(report.Currencies[0].AccountCount, Is.EqualTo(1));
            Assert.That(report.Currencies[0].CollectedAmount, Is.EqualTo(100m));
            Assert.That(report.Currencies[0].EffectivenessPercent, Is.EqualTo(20m));
            Assert.That(report.Currencies[1].AccountCount, Is.EqualTo(2));
            Assert.That(report.Currencies[1].AccountsWithPayments, Is.EqualTo(1));
            Assert.That(report.Currencies[1].TotalDebtAmount, Is.EqualTo(1500m));
            Assert.That(report.Currencies[1].CollectedAmount, Is.EqualTo(350m));
            Assert.That(report.Currencies[1].EffectivenessPercent, Is.EqualTo(23.33m));
            Assert.That(report.From, Is.EqualTo(new DateOnly(2026, 1, 1)));
        });
    }

    [Test]
    public void CreateReport_returns_zero_effectiveness_for_zero_debt()
    {
        var report = Endpoint.CreateReport(
            null,
            null,
            [new CurrencyAccountAggregate("PLN", 1, 0m)],
            [],
            DateTimeOffset.UtcNow);

        Assert.That(report.Currencies.Single().EffectivenessPercent, Is.Zero);
    }

    [Test]
    public async Task GenerateReport_reads_persisted_accounts_and_filters_payments_by_inclusive_dates()
    {
        var options = new DbContextOptionsBuilder<PaymentsDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        await using var dbContext = new PaymentsDbContext(options);
        var account = FinancialAccount.Create(
            Guid.NewGuid(),
            "PLN",
            1000m,
            100m,
            50m,
            0m,
            InterestType.None,
            new DateOnly(2026, 1, 1),
            DateTimeOffset.UtcNow);
        var noPaymentAccount = FinancialAccount.Create(
            Guid.NewGuid(),
            "PLN",
            500m,
            0m,
            0m,
            0m,
            InterestType.None,
            new DateOnly(2026, 1, 1),
            DateTimeOffset.UtcNow);
        var accountPayment = ManualPayment.Create(
            account.AccountId,
            "receipt",
            new DateTimeOffset(2026, 6, 30, 18, 30, 0, TimeSpan.FromHours(2)),
            300m,
            250m,
            40m,
            10m,
            DateTimeOffset.UtcNow);
        var outOfRangePayment = ManualPayment.Create(
            account.AccountId,
            "receipt-old",
            new DateTimeOffset(2025, 12, 31, 23, 0, 0, TimeSpan.Zero),
            100m,
            100m,
            0m,
            0m,
            DateTimeOffset.UtcNow);
        dbContext.Accounts.AddRange(account, noPaymentAccount);
        dbContext.Payments.AddRange(accountPayment, outOfRangePayment);
        await dbContext.SaveChangesAsync();

        var report = await Endpoint.GenerateReportAsync(
            dbContext,
            new DateOnly(2026, 1, 1),
            new DateOnly(2026, 6, 30),
            new DateTimeOffset(2026, 7, 1, 0, 0, 0, TimeSpan.Zero),
            CancellationToken.None);

        var currency = report.Currencies.Single();
        Assert.Multiple(() =>
        {
            Assert.That(currency.AccountCount, Is.EqualTo(2));
            Assert.That(currency.AccountsWithPayments, Is.EqualTo(1));
            Assert.That(currency.TotalDebtAmount, Is.EqualTo(1650m));
            Assert.That(currency.CollectedAmount, Is.EqualTo(300m));
            Assert.That(currency.EffectivenessPercent, Is.EqualTo(18.18m));
        });
    }

    [Test]
    public async Task ManagersPolicy_allows_only_authenticated_manager_group_members()
    {
        var manager = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim("groups", "/department/managers")],
            "test"));
        var negotiator = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim("groups", "/negotiators")],
            "test"));
        var unauthenticatedManager = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim("groups", "/managers")]));

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddAuthorization(options =>
            options.AddPolicy(
                ManagerAuthorization.PolicyName,
                ManagerAuthorization.CreatePolicy()));
        using var provider = services.BuildServiceProvider();
        var authorization = provider.GetRequiredService<IAuthorizationService>();
        var managerAccess = await authorization.AuthorizeAsync(
            manager,
            null,
            ManagerAuthorization.PolicyName);
        var negotiatorAccess = await authorization.AuthorizeAsync(
            negotiator,
            null,
            ManagerAuthorization.PolicyName);
        var anonymousAccess = await authorization.AuthorizeAsync(
            unauthenticatedManager,
            null,
            ManagerAuthorization.PolicyName);

        Assert.Multiple(() =>
        {
            Assert.That(managerAccess.Succeeded, Is.True);
            Assert.That(negotiatorAccess.Succeeded, Is.False);
            Assert.That(anonymousAccess.Succeeded, Is.False);
        });
    }
}
