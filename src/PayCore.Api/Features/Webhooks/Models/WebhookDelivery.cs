namespace PayCore.Api.Features.Webhooks.Models;

/// <summary>
/// Tracks each outbound webhook POST attempt.
/// Lives in AuditDbContext — observability, not business state.
/// </summary>
public class WebhookDelivery
{
    public Guid Id { get; set; }
    public Guid WebhookSubscriptionId { get; set; }
    public Guid TransferId { get; set; }

    /// <summary>JSON payload that was (or will be) sent to the subscriber URL.</summary>
    public string Payload { get; set; } = default!;

    public int AttemptCount { get; set; }
    public DateTimeOffset? LastAttemptAt { get; set; }

    /// <summary>HTTP status code from the last delivery attempt. Null if not yet attempted.</summary>
    public int? StatusCode { get; set; }

    public bool Delivered { get; set; }
    public string? FailureReason { get; set; }

    public DateTimeOffset CreatedAt { get; set; }
}
