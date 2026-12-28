using Microsoft.Extensions.DependencyInjection;

namespace PaymentsApp.ApiService.Features.InterestAccrual;

public sealed class InterestAccrualWorker(
    IServiceScopeFactory serviceScopeFactory,
    TimeProvider timeProvider,
    ILogger<InterestAccrualWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            var succeeded = await AccrueOnceAsync(stoppingToken);
            var delay = succeeded ? TimeSpan.FromDays(1) : TimeSpan.FromMinutes(5);
            await Task.Delay(delay, timeProvider, stoppingToken);
        }
    }

    private async Task<bool> AccrueOnceAsync(CancellationToken cancellationToken)
    {
        try
        {
            await using var scope = serviceScopeFactory.CreateAsyncScope();
            var service = scope.ServiceProvider.GetRequiredService<InterestAccrualService>();
            var updatedAccounts = await service.AccrueAsync(
                timeProvider.GetUtcNow(),
                cancellationToken);
            logger.LogInformation(
                "Accrued interest for {AccountCount} financial accounts.",
                updatedAccounts);
            return true;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Failed to accrue interest for financial accounts.");
            return false;
        }
    }
}
