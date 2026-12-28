using CasesApp.ApiService.Domain;
using CasesApp.ApiService.Features.DebtCases.AutoClose;
using CasesApp.ApiService.Features.DebtCases.Commission;
using CasesApp.ApiService.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace CasesApp.Tests;

public sealed class CommissionInvoiceGenerationTests
{
    [Test]
    public async Task GeneratesInvoiceFromFullAccountAmountWhenFullyRepaid()
    {
        var fixture = await CreateClosedCaseAsync();
        await using var dbContext = fixture.DbContext;
        var payments = new TestPaymentBalanceClient(
            new PaymentAccountBalance(0, 0, 0, "PLN", 1_000, 1_000, 0));
        var service = CreateService(dbContext, payments);

        await service.ProcessAsync(CancellationToken.None);

        var invoice = await dbContext.CommissionInvoices.SingleAsync();
        Assert.That(invoice.DebtCaseId, Is.EqualTo(fixture.DebtCase.Id));
        Assert.That(
            invoice.CalculationBasis,
            Is.EqualTo(CommissionCalculationBasis.FullAccountAmount));
        Assert.That(invoice.CommissionBase, Is.EqualTo(1_000));
        Assert.That(invoice.RatePercent, Is.EqualTo(10));
        Assert.That(invoice.CommissionAmount, Is.EqualTo(100));
        Assert.That(invoice.Currency, Is.EqualTo("PLN"));
    }

    [Test]
    public async Task GeneratesInvoiceFromCollectedPaymentsWhenPartiallyRepaid()
    {
        var fixture = await CreateClosedCaseAsync();
        await using var dbContext = fixture.DbContext;
        var payments = new TestPaymentBalanceClient(
            new PaymentAccountBalance(400, 300, 0, "EUR", 1_000, 300, 700));
        var service = CreateService(dbContext, payments);

        await service.ProcessAsync(CancellationToken.None);

        var invoice = await dbContext.CommissionInvoices.SingleAsync();
        Assert.That(invoice.DebtCaseId, Is.EqualTo(fixture.DebtCase.Id));
        Assert.That(
            invoice.CalculationBasis,
            Is.EqualTo(CommissionCalculationBasis.CollectedPayments));
        Assert.That(invoice.CommissionBase, Is.EqualTo(300));
        Assert.That(invoice.CommissionAmount, Is.EqualTo(30));
        Assert.That(invoice.Currency, Is.EqualTo("EUR"));
    }

    [Test]
    public async Task ProcessingClosedCaseAgainDoesNotCreateAnotherInvoice()
    {
        var fixture = await CreateClosedCaseAsync();
        await using var dbContext = fixture.DbContext;
        var payments = new TestPaymentBalanceClient(
            new PaymentAccountBalance(400, 300, 0, "PLN", 1_000, 300, 700));
        var service = CreateService(dbContext, payments);

        await service.ProcessAsync(CancellationToken.None);
        var originalInvoice = await dbContext.CommissionInvoices.SingleAsync();
        await service.ProcessAsync(CancellationToken.None);

        var storedInvoices = await dbContext.CommissionInvoices.ToListAsync();
        Assert.That(storedInvoices, Has.Count.EqualTo(1));
        Assert.That(storedInvoices[0].Id, Is.EqualTo(originalInvoice.Id));
        Assert.That(payments.RequestedCaseIds, Is.EqualTo(new[] { fixture.DebtCase.Id }));
    }

    private static async Task<(DebtCaseDbContext DbContext, DebtCase DebtCase)> CreateClosedCaseAsync()
    {
        var debtCase = DebtCase.Create(
            Guid.NewGuid(),
            Guid.NewGuid(),
            $"external-{Guid.NewGuid():N}",
            $"document-{Guid.NewGuid():N}",
            new DateOnly(2026, 1, 1),
            new DateOnly(2026, 2, 1),
            new Debtor("Test Debtor", "1234567890", []));
        debtCase.Activate(DateTimeOffset.UtcNow);
        debtCase.Close(
            DebtCaseClosureReason.ActivationPeriodElapsed,
            DateTimeOffset.UtcNow);

        var options = new DbContextOptionsBuilder<DebtCaseDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        var dbContext = new DebtCaseDbContext(options);
        dbContext.DebtCases.Add(debtCase);
        await dbContext.SaveChangesAsync();

        return (dbContext, debtCase);
    }

    private static CommissionInvoiceGenerationService CreateService(
        DebtCaseDbContext dbContext,
        IPaymentBalanceClient payments) =>
        new(
            dbContext,
            payments,
            Options.Create(new CommissionOptions { RatePercent = 10 }),
            TimeProvider.System,
            NullLogger<CommissionInvoiceGenerationService>.Instance);

    private sealed class TestPaymentBalanceClient(PaymentAccountBalance balance)
        : IPaymentBalanceClient
    {
        public List<Guid> RequestedCaseIds { get; } = [];

        public Task<PaymentAccountBalance> GetBalanceAsync(
            Guid caseId,
            CancellationToken cancellationToken)
        {
            RequestedCaseIds.Add(caseId);
            return Task.FromResult(balance);
        }
    }
}
