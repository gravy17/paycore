namespace PayCore.Api.Infrastructure.Auth;

/// <summary>
/// Stores a hashed API key against an OwnerId.
/// Raw keys are never persisted — only SHA-256 hashes.
/// Keys are generated once at account creation and never retrievable again.
/// </summary>
public class ApiKey
{
    public Guid Id { get; set; }

    /// <summary>Matches Account.OwnerId — the logical owner identity.</summary>
    public string OwnerId { get; set; } = default!;

    /// <summary>SHA-256 hash of the raw API key. Never store plaintext.</summary>
    public string KeyHash { get; set; } = default!;

    public DateTimeOffset CreatedAt { get; set; }
}
