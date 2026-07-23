using Microsoft.EntityFrameworkCore;
using PayCore.Api.Features.Transfers.Models;
using PayCore.Api.Features.Transfers;
using PayCore.Api.Infrastructure.Data;

namespace PayCore.Api.Infrastructure.Workers;

/// <summary>
/// Polls for Pending transfers and processes them to Completed or Failed.
/// On startup, resets any transfers stuck in Processing (crash recovery).
/// </summary>
public class TransferProcessorWorker : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IConfiguration _config;
    private readonly ILogger<TransferProcessorWorker> _logger;

    public TransferProcessorWorker(
        IServiceScopeFactory scopeFactory,
        IConfiguration config,
        ILogger<TransferProcessorWorker> logger)
    {
        _scopeFactory = scopeFactory;
        _config       = config;
        _logger       = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _logger.LogInformation("TransferProcessorWorker starting.");

        await ResetStaleProcessingTransfersAsync(stoppingToken);

        var intervalSeconds = _config.GetValue("Workers:TransferProcessor:PollingIntervalSeconds", 5);
        var interval        = TimeSpan.FromSeconds(intervalSeconds);

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await ProcessPendingBatchAsync(stoppingToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogError(ex, "Unhandled error in TransferProcessorWorker.");
            }

            await Task.Delay(interval, stoppingToken);
        }

        _logger.LogInformation("TransferProcessorWorker stopped.");
    }

    /// <summary>
    /// On startup: any transfer stuck in Processing means the worker crashed
    /// mid-flight. Reset to Pending so it gets reprocessed.
    /// Threshold is configurable (default 2 minutes).
    /// </summary>
    private async Task ResetStaleProcessingTransfersAsync(CancellationToken ct)
    {
        var thresholdMinutes = _config.GetValue("Workers:TransferProcessor:StaleProcessingThresholdMinutes", 2);
        var threshold        = DateTimeOffset.UtcNow.AddMinutes(-thresholdMinutes);

        using var scope = _scopeFactory.CreateScope();
        var db          = scope.ServiceProvider.GetRequiredService<PayCoreDbContext>();

        var stale = await db.Transfers
            .Where(t => t.Status == TransferStatus.Processing && t.CreatedAt < threshold)
            .ToListAsync(ct);

        if (stale.Count > 0)
        {
            _logger.LogWarning("Resetting {Count} stale Processing transfer(s) to Pending.", stale.Count);
            foreach (var t in stale)
                t.Status = TransferStatus.Pending;
            await db.SaveChangesAsync(ct);
        }
    }

    private async Task ProcessPendingBatchAsync(CancellationToken ct)
    {
        using var scope = _scopeFactory.CreateScope();
        var db          = scope.ServiceProvider.GetRequiredService<PayCoreDbContext>();

        var batchSize = _config.GetValue("Workers:TransferProcessor:BatchSize", 10);

        var pending = await db.Transfers
            .Where(t => t.Status == TransferStatus.Pending)
            .OrderBy(t => t.CreatedAt)
            .Take(batchSize)
            .ToListAsync(ct);

        foreach (var transfer in pending)
        {
            using var innerScope   = _scopeFactory.CreateScope();
            var transferService    = innerScope.ServiceProvider.GetRequiredService<ITransferService>();
            _logger.LogDebug("Processing transfer {TransferId}.", transfer.Id);
            await transferService.ProcessAsync(transfer.Id);
        }
    }
}
