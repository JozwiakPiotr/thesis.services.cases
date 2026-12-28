using CasesApp.ApiService.Domain;
using CasesApp.ApiService.Features.DebtCases.AutoClose;
using CasesApp.ApiService.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace CasesApp.ApiService.Features.DebtCases.Commission;

public sealed class CommissionInvoiceGenerationService(
    DebtCaseDbContext dbContext,
    IPaymentBalanceClient paymentBalanceClient,
    IOptions<CommissionOptions> options,
    TimeProvider timeProvider,
    ILogger<CommissionInvoiceGenerationService> logger)
{
    private readonly decimal _ratePercent = options.Value.RatePercent;

    public async Task ProcessAsync(CancellationToken cancellationToken)
    {
        var closedCasesWithoutInvoice = await dbContext.DebtCases
            .Where(debtCase =>
                debtCase.LifecycleStatus == DebtCaseLifecycleStatus.Closed
                && !dbContext.CommissionInvoices.Any(
                    invoice => invoice.DebtCaseId == debtCase.Id))
            .Select(debtCase => debtCase.Id)
            .ToListAsync(cancellationToken);

        foreach (var caseId in closedCasesWithoutInvoice)
        {
            try
            {
                var account = await paymentBalanceClient.GetBalanceAsync(
                    caseId,
                    cancellationToken);
                var fullyRepaid = account.TotalRemaining == 0;
                var calculationBasis = fullyRepaid
                    ? CommissionCalculationBasis.FullAccountAmount
                    : CommissionCalculationBasis.CollectedPayments;
                var commissionBase = fullyRepaid ? account.TotalOriginal : account.TotalPaid;
                var invoice = CommissionInvoice.Create(
                    caseId,
                    account.Currency,
                    calculationBasis,
                    commissionBase,
                    _ratePercent,
                    timeProvider.GetUtcNow());

                await dbContext.CommissionInvoices.AddAsync(invoice, cancellationToken);
                try
                {
                    await dbContext.SaveChangesAsync(cancellationToken);
                    logger.LogInformation(
                        "Generated commission invoice {InvoiceId} for closed case {CaseId}.",
                        invoice.Id,
                        caseId);
                }
                catch (DbUpdateException)
                {
                    dbContext.Entry(invoice).State = EntityState.Detached;
                    if (!await dbContext.CommissionInvoices.AnyAsync(
                            item => item.DebtCaseId == caseId,
                            cancellationToken))
                    {
                        throw;
                    }
                }
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception exception)
            {
                logger.LogWarning(
                    exception,
                    "Could not generate a commission invoice for closed case {CaseId}; it will be retried.",
                    caseId);
            }
        }
    }
}
