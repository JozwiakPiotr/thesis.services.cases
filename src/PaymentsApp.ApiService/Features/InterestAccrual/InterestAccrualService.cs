using Microsoft.EntityFrameworkCore;
using PaymentsApp.ApiService.Domain;
using PaymentsApp.ApiService.Infrastructure.Persistence;

namespace PaymentsApp.ApiService.Features.InterestAccrual;

public sealed class InterestAccrualService(PaymentsDbContext dbContext)
{
    public async Task<int> AccrueAsync(
        DateTimeOffset calculatedAt,
        CancellationToken cancellationToken)
    {
        var accounts = await dbContext.Accounts
            .Where(account => account.InterestType != InterestType.None)
            .ToListAsync(cancellationToken);

        var updatedAccounts = 0;
        foreach (var account in accounts)
        {
            if (account.InterestLastCalculatedAt >= calculatedAt)
            {
                continue;
            }

            account.AccrueInterest(calculatedAt);
            updatedAccounts++;
        }

        if (updatedAccounts > 0)
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }

        return updatedAccounts;
    }
}
