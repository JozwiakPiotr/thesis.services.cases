using CasesApp.ApiService.Domain;
using CasesApp.ApiService.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace CasesApp.ApiService.Features.DebtCases.AutoClose;

public sealed class AutoCloseCasesService(
    DebtCaseDbContext dbContext,
    IPaymentBalanceClient paymentBalanceClient,
    TimeProvider timeProvider,
    ILogger<AutoCloseCasesService> logger)
{
    private static readonly TimeSpan AutomaticClosurePeriod = TimeSpan.FromDays(30);

    public async Task ProcessAsync(CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        var overdueCases = await dbContext.DebtCases
            .Where(debtCase =>
                debtCase.LifecycleStatus == DebtCaseLifecycleStatus.Active
                && debtCase.ActivatedAt <= now - AutomaticClosurePeriod)
            .ToListAsync(cancellationToken);

        foreach (var debtCase in overdueCases)
        {
            if (debtCase.Close(DebtCaseClosureReason.ActivationPeriodElapsed, now))
            {
                logger.LogInformation(
                    "Automatically closed case {CaseId} because its 30-day activation period elapsed.",
                    debtCase.Id);
            }
        }

        await dbContext.SaveChangesAsync(cancellationToken);

        var activeCases = await dbContext.DebtCases
            .Where(debtCase => debtCase.LifecycleStatus == DebtCaseLifecycleStatus.Active)
            .ToListAsync(cancellationToken);

        foreach (var debtCase in activeCases)
        {
            try
            {
                var balance = await paymentBalanceClient.GetBalanceAsync(
                    debtCase.Id,
                    cancellationToken);
                if (balance.PrincipalRemaining == 0 && balance.InterestRemaining == 0)
                {
                    if (debtCase.Close(DebtCaseClosureReason.PaidPrincipalAndInterest, now))
                    {
                        logger.LogInformation(
                            "Automatically closed case {CaseId} because principal and interest were paid.",
                            debtCase.Id);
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
                    "Could not check the Payments API balance for active case {CaseId}; the case will be retried.",
                    debtCase.Id);
            }
        }

        await dbContext.SaveChangesAsync(cancellationToken);
    }
}

public sealed class AutoCloseCasesOptions
{
    public int IntervalMinutes { get; init; } = 5;
}
