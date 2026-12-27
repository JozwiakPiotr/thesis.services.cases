using Microsoft.Extensions.Options;

namespace CasesApp.ApiService.Infrastructure.Keycloak;

public sealed class NegotiatorSyncWorker(
    IServiceScopeFactory serviceScopeFactory,
    IOptions<NegotiatorSyncOptions> options,
    ILogger<NegotiatorSyncWorker> logger) : BackgroundService
{
    public override async Task StartAsync(CancellationToken cancellationToken)
    {
        await SynchronizeOnceAsync(cancellationToken);
        await base.StartAsync(cancellationToken);
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(options.Value.IntervalMinutes));

        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            await SynchronizeOnceAsync(stoppingToken);
        }
    }

    private async Task SynchronizeOnceAsync(CancellationToken cancellationToken)
    {
        try
        {
            await using var scope = serviceScopeFactory.CreateAsyncScope();
            var synchronizationService = scope.ServiceProvider
                .GetRequiredService<INegotiatorSynchronizationService>();
            await synchronizationService.SynchronizeAsync(cancellationToken);
            logger.LogInformation("Synchronized negotiators from Keycloak.");
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Failed to synchronize negotiators from Keycloak.");
        }
    }
}
