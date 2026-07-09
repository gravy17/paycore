namespace PayCore.Api.Features.Transfers.Models;

public record CreateTransferRequest(
    string IdempotencyKey,
    Guid SourceAccountId,
    Guid DestinationAccountId,
    string Currency,
    decimal Amount,
    string? Narration = null);

public record TransferResponse(
    Guid Id,
    string IdempotencyKey,
    Guid SourceAccountId,
    Guid DestinationAccountId,
    string Currency,
    decimal Amount,
    decimal SourceAmount,
    decimal DestinationAmount,
    decimal? ConversionRate,
    string Narration,
    string Status,
    string? FailureReason,
    DateTimeOffset CreatedAt,
    DateTimeOffset? ProcessedAt);
