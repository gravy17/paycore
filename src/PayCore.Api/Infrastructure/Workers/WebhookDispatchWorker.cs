using Microsoft.EntityFrameworkCore;
using PayCore.Api.Features.Webhooks.Models;
using PayCore.Api.Infrastructure.Data;
using PayCore.Api.Infrastructure.Security;
using System.Text;

namespace PayCore.Api.Infrastructure.Workers;

/// <summary>
/// Polls for undelivered WebhookDelivery records and POSTs them
/// to the registered subscriber URL with HMAC-SHA256 signatures.
/// Respects exponential backoff — does not retry before the backoff
/// window has elapsed.
/// </summary>
public class WebhookDispatchWorker : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IConfiguration _config;
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly ILogger<WebhookDispatchWorker> _logger;

    public WebhookDispatchWorker(
        IServiceScopeFactory scopeFactory,
        IConfiguration config,
        IHttpClientFactory httpClientFactory,
        ILogger<WebhookDispatchWorker> logger)
    {
        _scopeFactory      = scopeFactory;
        _config            = config;
        _httpClientFactory = httpClientFactory;
        _logger            = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _logger.LogInformation("WebhookDispatchWorker starting.");

        var intervalSeconds = _config.GetValue("Workers:WebhookDispatch:PollingIntervalSeconds", 10);
        var interval        = TimeSpan.FromSeconds(intervalSeconds);

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await DispatchPendingDeliveriesAsync(stoppingToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogError(ex, "Unhandled error in WebhookDispatchWorker.");
            }

            await Task.Delay(interval, stoppingToken);
        }

        _logger.LogInformation("WebhookDispatchWorker stopped.");
    }

    private async Task DispatchPendingDeliveriesAsync(CancellationToken ct)
    {
        var maxAttempts   = _config.GetValue("Workers:WebhookDispatch:MaxAttempts", 3);
        var backoffConfig = _config.GetSection("Workers:WebhookDispatch:BackoffSeconds")
                                   .Get<int[]>() ?? [30, 300, 1800];

        using var scope = _scopeFactory.CreateScope();
        var auditDb     = scope.ServiceProvider.GetRequiredService<AuditDbContext>();
        var payCoreDb   = scope.ServiceProvider.GetRequiredService<PayCoreDbContext>();
        var hmac        = scope.ServiceProvider.GetRequiredService<IHmacSignatureService>();

        var now       = DateTimeOffset.UtcNow;
        var candidates = await auditDb.WebhookDeliveries
            .Where(d => !d.Delivered && d.AttemptCount < maxAttempts)
            .ToListAsync(ct);

        var pending = candidates
            .Where(d => d.LastAttemptAt == null ||
                        d.LastAttemptAt.Value.AddSeconds(
                            backoffConfig[Math.Min(d.AttemptCount, backoffConfig.Length - 1)]) <= now)
            .ToList();

        foreach (var delivery in pending)
            await AttemptDeliveryAsync(delivery, payCoreDb, auditDb, hmac, ct);
    }

    private async Task AttemptDeliveryAsync(
        WebhookDelivery delivery,
        PayCoreDbContext payCoreDb,
        AuditDbContext auditDb,
        IHmacSignatureService hmac,
        CancellationToken ct)
    {
        var subscription = await payCoreDb.WebhookSubscriptions
            .FindAsync([delivery.WebhookSubscriptionId], ct);

        if (subscription is null || !subscription.IsActive)
        {
            _logger.LogWarning(
                "Skipping delivery {DeliveryId} — subscription {SubscriptionId} not found or inactive.",
                delivery.Id, delivery.WebhookSubscriptionId);
            delivery.Delivered     = true;
            delivery.FailureReason = "Subscription not found or inactive.";
            await auditDb.SaveChangesAsync(ct);
            return;
        }

        var signature = hmac.Sign(subscription.Secret, delivery.Payload);
        var client    = _httpClientFactory.CreateClient("WebhookClient");

        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, subscription.Url)
            {
                Content = new StringContent(delivery.Payload, Encoding.UTF8, "application/json")
            };
            request.Headers.Add("X-PayCore-Signature", signature);

            var response = await client.SendAsync(request, ct);

            delivery.AttemptCount++;
            delivery.LastAttemptAt = DateTimeOffset.UtcNow;
            delivery.StatusCode    = (int)response.StatusCode;

            if (response.IsSuccessStatusCode)
            {
                delivery.Delivered = true;
                _logger.LogInformation(
                    "Webhook delivered for transfer {TransferId} on attempt {Attempt}.",
                    delivery.TransferId, delivery.AttemptCount);
            }
            else
            {
                delivery.FailureReason = $"HTTP {(int)response.StatusCode} {response.ReasonPhrase}";
                _logger.LogWarning(
                    "Webhook delivery failed for transfer {TransferId}. Attempt {Attempt}. Status {Status}.",
                    delivery.TransferId, delivery.AttemptCount, (int)response.StatusCode);
            }
        }
        catch (Exception ex)
        {
            delivery.AttemptCount++;
            delivery.LastAttemptAt = DateTimeOffset.UtcNow;
            delivery.FailureReason = ex.Message;

            _logger.LogWarning(ex,
                "Webhook dispatch threw for transfer {TransferId}. Attempt {Attempt}.",
                delivery.TransferId, delivery.AttemptCount);
        }

        await auditDb.SaveChangesAsync(ct);
    }
}
