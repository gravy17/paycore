namespace PayCore.Api.Features.Accounts.Models;

public record CreateAccountRequest(string OwnerId, string Currency);

public record PatchAccountRequest(bool IsActive);

public record AccountResponse(
    Guid Id,
    string OwnerId,
    string Currency,
    decimal Balance,
    bool IsActive,
    DateTimeOffset CreatedAt);

/// <summary>
/// Returned only on account creation. ApiKey is shown once and never again —
/// the caller must store it securely.
/// </summary>
public record CreateAccountResponse(
    Guid Id,
    string OwnerId,
    string Currency,
    decimal Balance,
    bool IsActive,
    DateTimeOffset CreatedAt,
    string ApiKey)
{
    /// <summary>Convenience cast to the base response shape (strips ApiKey).</summary>
    public AccountResponse ToAccountResponse() =>
        new(Id, OwnerId, Currency, Balance, IsActive, CreatedAt);
}

public record TransferFilterParams(
    string? Status   = null,
    string? Currency = null,
    DateTimeOffset? From     = null,
    DateTimeOffset? To       = null,
    int Page     = 1,
    int PageSize = 20);

public record PagedResult<T>(int Page, int PageSize, int Total, IEnumerable<T> Items);
