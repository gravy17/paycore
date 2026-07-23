using Microsoft.EntityFrameworkCore;
using PayCore.Api.Features.Accounts.Models;
using PayCore.Api.Features.Transfers.Models;
using PayCore.Api.Infrastructure.Audit;
using PayCore.Api.Infrastructure.Auth;
using PayCore.Api.Infrastructure.Data;
using PayCore.Api.Infrastructure.Exceptions;

namespace PayCore.Api.Features.Accounts;

public interface IAccountService
{
    /// <summary>Unauthenticated — returns the account plus a one-time API key.</summary>
    Task<CreateAccountResponse> CreateAsync(CreateAccountRequest request);
    Task<AccountResponse> GetByIdAsync(Guid id, string callerId);
    Task<AccountResponse> DeactivateAsync(Guid id, string callerId);
    Task<PagedResult<TransferResponse>> GetTransfersAsync(Guid accountId, TransferFilterParams filters, string callerId);
}

public class AccountService : IAccountService
{
    private readonly PayCoreDbContext _db;
    private readonly IAuditService _audit;
    private readonly IApiKeyService _apiKeys;

    public AccountService(PayCoreDbContext db, IAuditService audit, IApiKeyService apiKeys)
    {
        _db      = db;
        _audit   = audit;
        _apiKeys = apiKeys;
    }

    public async Task<CreateAccountResponse> CreateAsync(CreateAccountRequest request)
    {
        var currency = request.Currency.ToUpperInvariant();

        // Fast pre-check for the common case — the unique index below is the real guarantee.
        var exists = await _db.Accounts.AnyAsync(a =>
            a.OwnerId == request.OwnerId && a.Currency == currency);
        if (exists)
            throw new DuplicateAccountException(request.OwnerId, currency);

        var account = new Account
        {
            Id        = Guid.NewGuid(),
            OwnerId   = request.OwnerId,
            Currency  = currency,
            Balance   = 0,
            IsActive  = true,
            CreatedAt = DateTimeOffset.UtcNow
        };

        _db.Accounts.Add(account);

        try
        {
            await _db.SaveChangesAsync();
        }
        catch (DbUpdateException)
        {
            // Two concurrent requests raced past the pre-check — the unique index caught it.
            throw new DuplicateAccountException(request.OwnerId, currency);
        }

        // Generate API key — returned once, never again
        var rawKey = await _apiKeys.GenerateAsync(account.OwnerId);

        await _audit.LogAsync("Account", account.Id, "AccountCreated", new
        {
            ownerId        = account.OwnerId,
            currency       = account.Currency,
            initialBalance = 0
        });

        return new CreateAccountResponse(
            account.Id, account.OwnerId, account.Currency,
            account.Balance, account.IsActive, account.CreatedAt,
            ApiKey: rawKey);
    }

    public async Task<AccountResponse> GetByIdAsync(Guid id, string callerId)
    {
        var account = await _db.Accounts.FindAsync(id)
            ?? throw new AccountNotFoundException(id);

        EnforceOwnership(account, callerId);
        return MapToResponse(account);
    }

    public async Task<AccountResponse> DeactivateAsync(Guid id, string callerId)
    {
        var account = await _db.Accounts.FindAsync(id)
            ?? throw new AccountNotFoundException(id);

        EnforceOwnership(account, callerId);

        if (!account.IsActive)
            throw new AccountAlreadyInactiveException(id);

        account.IsActive = false;
        await _db.SaveChangesAsync();

        await _audit.LogAsync("Account", account.Id, "AccountDeactivated", new
        {
            ownerId               = account.OwnerId,
            currency              = account.Currency,
            balanceAtDeactivation = account.Balance
        });

        return MapToResponse(account);
    }

    public async Task<PagedResult<TransferResponse>> GetTransfersAsync(
        Guid accountId, TransferFilterParams filters, string callerId)
    {
        var account = await _db.Accounts.FindAsync(accountId)
            ?? throw new AccountNotFoundException(accountId);

        EnforceOwnership(account, callerId);

        var query = _db.Transfers
            .Where(t => t.SourceAccountId == accountId || t.DestinationAccountId == accountId);

        if (!string.IsNullOrWhiteSpace(filters.Status)
            && Enum.TryParse<TransferStatus>(filters.Status, ignoreCase: true, out var status))
            query = query.Where(t => t.Status == status);

        if (!string.IsNullOrWhiteSpace(filters.Currency))
            query = query.Where(t => t.Currency == filters.Currency.ToUpperInvariant());

        if (filters.From.HasValue)
            query = query.Where(t => t.CreatedAt >= filters.From.Value);

        if (filters.To.HasValue)
            query = query.Where(t => t.CreatedAt <= filters.To.Value);

        var total = await query.CountAsync();
        var items = await query
            .OrderByDescending(t => t.CreatedAt)
            .Skip((filters.Page - 1) * filters.PageSize)
            .Take(filters.PageSize)
            .ToListAsync();

        return new PagedResult<TransferResponse>(
            filters.Page, filters.PageSize, total,
            items.Select(MapTransferToResponse));
    }

    // ── Helpers ───────────────────────────────────────────────────────────

    private static void EnforceOwnership(Account account, string callerId)
    {
        if (!account.OwnerId.Equals(callerId, StringComparison.Ordinal))
            throw new ForbiddenException($"account '{account.Id}'");
    }

    private static AccountResponse MapToResponse(Account a) =>
        new(a.Id, a.OwnerId, a.Currency, a.Balance, a.IsActive, a.CreatedAt);

    private static TransferResponse MapTransferToResponse(Transfer t) =>
        new(t.Id, t.IdempotencyKey, t.SourceAccountId, t.DestinationAccountId,
            t.Currency, t.Amount, t.SourceAmount, t.DestinationAmount,
            t.ConversionRate, t.Narration, t.Status.ToString(),
            t.FailureReason, t.CreatedAt, t.ProcessedAt);
}
