using Microsoft.EntityFrameworkCore;
using PaymentsApp.ApiService.Domain;
using PaymentsApp.ApiService.Infrastructure.Persistence;

namespace PaymentsApp.ApiService.Features.InterestAccrual;

public sealed class InterestAccrualService(PaymentsDbContext dbContext)
{
    private const int MaximumConcurrencyAttempts = 5;

    public async Task<int> AccrueAsync(
        DateTimeOffset calculatedAt,
        CancellationToken cancellationToken)
    {
        var utcTicks = calculatedAt.ToUniversalTime().Ticks;
        calculatedAt = new DateTimeOffset(utcTicks - utcTicks % 10, TimeSpan.Zero);

        var accountIds = await dbContext.Accounts
            .AsNoTracking()
            .Where(account => account.InterestType != InterestType.None)
            .Select(account => account.AccountId)
            .ToListAsync(cancellationToken);

        var updatedAccounts = 0;
        foreach (var accountId in accountIds)
        {
            var accrued = false;
            for (var attempt = 0; attempt < MaximumConcurrencyAttempts; attempt++)
            {
                var account = await dbContext.Accounts
                    .AsNoTracking()
                    .SingleOrDefaultAsync(
                        item => item.AccountId == accountId,
                        cancellationToken);
                if (account is null || account.InterestLastCalculatedAt >= calculatedAt)
                {
                    accrued = true;
                    break;
                }

                var previousPrincipalPaid = account.PrincipalPaid;
                var previousCalculatedAt = account.InterestLastCalculatedAt;
                account.AccrueInterest(calculatedAt);

                var rowsUpdated = await dbContext.Accounts
                    .Where(item => item.AccountId == accountId
                        && item.PrincipalPaid == previousPrincipalPaid
                        && item.InterestLastCalculatedAt == previousCalculatedAt)
                    .ExecuteUpdateAsync(
                        setters => setters
                            .SetProperty(item => item.InterestAccrued, account.InterestAccrued)
                            .SetProperty(
                                item => item.InterestAccrualRemainder,
                                account.InterestAccrualRemainder)
                            .SetProperty(
                                item => item.InterestLastCalculatedAt,
                                account.InterestLastCalculatedAt),
                        cancellationToken);

                if (rowsUpdated == 1)
                {
                    accrued = true;
                    updatedAccounts++;
                    break;
                }
            }

            if (!accrued)
            {
                throw new DbUpdateConcurrencyException(
                    $"Could not accrue interest for account {accountId} after "
                    + $"{MaximumConcurrencyAttempts} concurrent changes.");
            }
        }

        return updatedAccounts;
    }
}
