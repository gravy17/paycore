namespace PayCore.Api.Infrastructure.Audit;

/// <summary>
/// Append-only record of every significant state change in the system.
/// Owned by AuditDbContext — never enlisted in business transactions,
/// so audit records survive rollbacks.
/// </summary>
public class AuditLog
{
    public Guid Id { get; set; }

    /// <summary>"Account", "Transfer", or "Webhook"</summary>
    public string EntityType { get; set; } = default!;

    /// <summary>
    /// Guid of the entity being audited. Not a FK — audit log is
    /// append-only and should not be a relational join target.
    /// </summary>
    public Guid EntityId { get; set; }

    /// <summary>
    /// e.g. "AccountCreated", "TransferCompleted", "WebhookDeliveryFailed"
    /// </summary>
    public string Action { get; set; } = default!;

    /// <summary>JSON snapshot of relevant state at the time of the action.</summary>
    public string Details { get; set; } = default!;

    public DateTimeOffset OccurredAt { get; set; }
}
