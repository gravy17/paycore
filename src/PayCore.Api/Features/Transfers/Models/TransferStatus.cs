namespace PayCore.Api.Features.Transfers.Models;

/// <summary>
/// Stored as string in the database — not int — so the schema
/// is human-readable and resilient to enum reordering.
/// Valid transitions: Pending → Processing → Completed | Failed
/// Completed and Failed are terminal — no further transitions.
/// </summary>
public enum TransferStatus
{
    Pending,
    Processing,
    Completed,
    Failed
}
