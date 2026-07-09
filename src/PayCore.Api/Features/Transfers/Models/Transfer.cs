namespace PayCore.Api.Features.Transfers.Models;

public class Transfer
{
    public Guid Id { get; set; }

    /// <summary>
    /// Caller-supplied unique key. Duplicate requests within 24hrs return
    /// the existing transfer unchanged. Enforced at application layer and
    /// backed by a UNIQUE index at the database layer.
    /// </summary>
    public string IdempotencyKey { get; set; } = default!;

    /// <summary>UTC expiry = CreatedAt + 24 hours.</summary>
    public DateTimeOffset IdempotencyKeyExpiresAt { get; set; }

    public Guid SourceAccountId { get; set; }
    public Guid DestinationAccountId { get; set; }

    /// <summary>ISO 4217 denomination the caller initiated the transfer in.</summary>
    public string Currency { get; set; } = default!;

    /// <summary>Face value in transfer currency.</summary>
    public decimal Amount { get; set; }

    /// <summary>Amount debited from source in source account's native currency.</summary>
    public decimal SourceAmount { get; set; }

    /// <summary>Amount credited to destination in destination account's native currency.</summary>
    public decimal DestinationAmount { get; set; }

    /// <summary>Null when source and destination share the same currency.</summary>
    public decimal? ConversionRate { get; set; }

    /// <summary>
    /// Human-readable description. Auto-generated from transfer fields
    /// if not supplied by the caller.
    /// </summary>
    public string Narration { get; set; } = default!;

    public TransferStatus Status { get; set; } = TransferStatus.Pending;

    public string? FailureReason { get; set; }

    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? ProcessedAt { get; set; }
}
