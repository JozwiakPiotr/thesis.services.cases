using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using PaymentsApp.ApiService.Domain;
using PaymentsApp.ApiService.Features.InterestAccrual;
using PaymentsApp.ApiService.Infrastructure.Persistence;

namespace CasesApp.Tests;

public sealed class InterestAccrualServiceTests
{
    [Test]
    public async Task AccrueAsync_IsIdempotentAcrossServiceRestarts()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<PaymentsDbContext>()
            .UseSqlite(connection)
            .Options;
        var calculatedAt = new DateTimeOffset(2026, 1, 2, 0, 0, 0, TimeSpan.Zero)
            .AddTicks(5);
        var persistedCalculationAt = new DateTimeOffset(2026, 1, 2, 0, 0, 0, TimeSpan.Zero);

        await using (var setupContext = new PaymentsDbContext(options))
        {
            await setupContext.Database.EnsureCreatedAsync();
            setupContext.Accounts.Add(FinancialAccount.Create(
                Guid.NewGuid(),
                "PLN",
                1000,
                0,
                0,
                10,
                InterestType.Statutory,
                new DateOnly(2026, 1, 1),
                calculatedAt));
            await setupContext.SaveChangesAsync();
        }

        await using (var firstRunContext = new PaymentsDbContext(options))
        {
            var service = new InterestAccrualService(firstRunContext);
            Assert.That(
                await service.AccrueAsync(calculatedAt, CancellationToken.None),
                Is.EqualTo(1));
        }

        await using (var restartedContext = new PaymentsDbContext(options))
        {
            var service = new InterestAccrualService(restartedContext);
            Assert.That(
                await service.AccrueAsync(calculatedAt, CancellationToken.None),
                Is.Zero);

            var account = await restartedContext.Accounts.SingleAsync();
            Assert.Multiple(() =>
            {
                Assert.That(account.InterestAccrued, Is.EqualTo(0.27m));
                Assert.That(account.InterestLastCalculatedAt, Is.EqualTo(persistedCalculationAt));
            });
        }
    }
}
