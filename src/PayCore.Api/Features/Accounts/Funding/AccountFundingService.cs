using PayCore.Api.Features.Accounts.Models;
using PayCore.Api.Infrastructure.Audit;
using PayCore.Api.Infrastructure.Data;
using PayCore.Api.Infrastructure.Exceptions;

namespace PayCore.Api.Features.Accounts.Funding;

public interface IAccountFundingService
{
    Task<FundAccountResponse> FundAsync(Guid accountId, FundAccountRequest request, string callerId);
}

/// <summary>
/// Test/dev-only helper to simulate money entering the system, since accounts
/// otherwise always start at a balance of 0 with no external funding source.
/// Wired up as Development-only in AccountFundingController.
/// </summary>
public class AccountFundingService : IAccountFundingService
{
    private readonly PayCoreDbContext _db;
    private readonly IAuditService _audit;

    public AccountFundingService(PayCoreDbContext db, IAuditService audit)
    {
        _db    = db;
        _audit = audit;
    }

    public async Task<FundAccountResponse> FundAsync(Guid accountId, FundAccountRequest request, string callerId)
    {
        var account = await _db.Accounts.FindAsync(accountId)
            ?? throw new AccountNotFoundException(accountId);

        if (!account.OwnerId.Equals(callerId, StringComparison.Ordinal))
            throw new ForbiddenException($"account '{accountId}'");

        if (!account.IsActive)
            throw new AccountFundingNotAllowedException(accountId);

        account.Balance += request.Amount;
        await _db.SaveChangesAsync();

        await _audit.LogAsync("Account", account.Id, "AccountFunded", new
        {
            ownerId        = account.OwnerId,
            currency       = account.Currency,
            amountCredited = request.Amount,
            narration      = request.Narration,
            newBalance     = account.Balance
        });

        return new FundAccountResponse(
            account.Id, account.Currency, request.Amount,
            account.Balance, DateTimeOffset.UtcNow);
    }
}
