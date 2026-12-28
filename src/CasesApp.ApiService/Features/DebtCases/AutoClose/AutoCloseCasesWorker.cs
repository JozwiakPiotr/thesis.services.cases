using CasesApp.ApiService.Features.DebtCases.Commission;
using Microsoft.Extensions.Options;

namespace CasesApp.ApiService.Features.DebtCases.AutoClose;

public sealed class AutoCloseCasesWorker(
    IServiceScopeFactory serviceScopeFactory,
    IOptions<AutoCloseCasesOptions> options,
    ILogger<AutoCloseCasesWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await Task.Yield();
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(options.Value.IntervalMinutes));

        do
        {
            try
            {
                await using var scope = serviceScopeFactory.CreateAsyncScope();
                var service = scope.ServiceProvider.GetRequiredService<AutoCloseCasesService>();
                await service.ProcessAsync(stoppingToken);
                var invoiceService =
                    scope.ServiceProvider.GetRequiredService<CommissionInvoiceGenerationService>();
                await invoiceService.ProcessAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception exception)
            {
                logger.LogError(exception, "Automatic case closure failed; it will be retried.");
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
