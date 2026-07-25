using Microsoft.EntityFrameworkCore;
using PayCore.Api.Features.Accounts.Models;
using PayCore.Api.Features.Transfers.ExchangeRates;
using PayCore.Api.Features.Transfers.Models;
using PayCore.Api.Features.Webhooks.Models;
using PayCore.Api.Infrastructure.Audit;
using PayCore.Api.Infrastructure.Data;
using PayCore.Api.Infrastructure.Exceptions;

namespace PayCore.Api.Features.Transfers;

public interface ITransferService
{
    Task<(TransferResponse response, bool isNew)> InitiateAsync(CreateTransferRequest request, string callerId);
    Task<TransferResponse> GetByIdAsync(Guid id, string callerId);
    Task ProcessAsync(Guid transferId);
}

public class TransferService : ITransferService
{
    private readonly PayCoreDbContext _db;
    private readonly AuditDbContext _auditDb;
    private readonly IAuditService _audit;
    private readonly IExchangeRateService _exchangeRates;

    public TransferService(
        PayCoreDbContext db,
        AuditDbContext auditDb,
        IAuditService audit,
        IExchangeRateService exchangeRates)
    {
        _db            = db;
        _auditDb       = auditDb;
        _audit         = audit;
        _exchangeRates = exchangeRates;
    }

    /// <summary>
    /// Idempotency logic:
    ///   - Key exists and within 24hrs → return existing, isNew = false
    ///   - Key exists and expired      → throw IdempotencyKeyExpiredException
    ///   - Key not found               → validate ownership, create, return new
    /// Race condition: if two simultaneous requests share the same key, the DB
    /// unique index ensures only one insert succeeds; the loser catches the
    /// exception and fetches + returns the winner's record.
    /// </summary>
    public async Task<(TransferResponse response, bool isNew)> InitiateAsync(
        CreateTransferRequest request, string callerId)
    {
        // Idempotency check first — before any other validation
        var existing = await _db.Transfers
            .FirstOrDefaultAsync(t => t.IdempotencyKey == request.IdempotencyKey);

        if (existing is not null)
        {
            if (DateTimeOffset.UtcNow > existing.IdempotencyKeyExpiresAt)
                throw new IdempotencyKeyExpiredException(request.IdempotencyKey);

            return (MapToResponse(existing), false);
        }

        // Validate accounts
        var source = await _db.Accounts.FindAsync(request.SourceAccountId)
            ?? throw new AccountNotFoundException(request.SourceAccountId);

        var destination = await _db.Accounts.FindAsync(request.DestinationAccountId)
            ?? throw new AccountNotFoundException(request.DestinationAccountId);

        // Ownership: caller must own the source account
        if (!source.OwnerId.Equals(callerId, StringComparison.Ordinal))
            throw new ForbiddenException($"account '{source.Id}'");

        if (!source.IsActive)
            throw new AccountInactiveException(source.Id, "source");

        if (!destination.IsActive)
            throw new AccountInactiveException(destination.Id, "destination");

        // Resolve exchange rate if cross-currency
        decimal conversionRate    = 1m;
        decimal sourceAmount;
        decimal destinationAmount;
        bool isCrossCurrency      = !string.Equals(source.Currency, request.Currency,
                                        StringComparison.OrdinalIgnoreCase)
                                 || !string.Equals(destination.Currency, request.Currency,
                                        StringComparison.OrdinalIgnoreCase);

        if (isCrossCurrency)
        {
            var toSourceRate  = await _exchangeRates.GetRateAsync(request.Currency, source.Currency);
            sourceAmount      = Math.Round(request.Amount * toSourceRate, 4);

            var toDestRate    = await _exchangeRates.GetRateAsync(request.Currency, destination.Currency);
            destinationAmount = Math.Round(request.Amount * toDestRate, 4);

            conversionRate    = Math.Round(toSourceRate / toDestRate, 6);
        }
        else
        {
            sourceAmount      = request.Amount;
            destinationAmount = request.Amount;
        }

        var narration = NarrationGenerator.Generate(
            request.Narration,
            request.Currency,
            request.Amount,
            request.SourceAccountId,
            request.DestinationAccountId,
            isCrossCurrency ? source.Currency : null,
            isCrossCurrency ? sourceAmount : null);

        var now      = DateTimeOffset.UtcNow;
        var transfer = new Transfer
        {
            Id                      = Guid.NewGuid(),
            IdempotencyKey          = request.IdempotencyKey,
            IdempotencyKeyExpiresAt = now.AddHours(24),
            SourceAccountId         = request.SourceAccountId,
            DestinationAccountId    = request.DestinationAccountId,
            Currency                = request.Currency.ToUpperInvariant(),
            Amount                  = request.Amount,
            SourceAmount            = sourceAmount,
            DestinationAmount       = destinationAmount,
            ConversionRate          = isCrossCurrency ? conversionRate : null,
            Narration               = narration,
            Status                  = TransferStatus.Pending,
            CreatedAt               = now
        };

        try
        {
            _db.Transfers.Add(transfer);
            await _db.SaveChangesAsync();
        }
        catch (DbUpdateException)
        {
            // Race: another request won the idempotency key race
            var winner = await _db.Transfers
                .FirstOrDefaultAsync(t => t.IdempotencyKey == request.IdempotencyKey);

            if (winner is not null)
                return (MapToResponse(winner), false);

            throw;
        }

        await _audit.LogAsync("Transfer", transfer.Id, "TransferInitiated", new
        {
            idempotencyKey       = transfer.IdempotencyKey,
            sourceAccountId      = transfer.SourceAccountId,
            destinationAccountId = transfer.DestinationAccountId,
            currency             = transfer.Currency,
            amount               = transfer.Amount,
            narration            = transfer.Narration
        });

        return (MapToResponse(transfer), true);
    }

    public async Task<TransferResponse> GetByIdAsync(Guid id, string callerId)
    {
        var transfer = await _db.Transfers.FindAsync(id)
            ?? throw new TransferNotFoundException(id);

        // Caller must own either the source or destination account
        var ownsSource = await _db.Accounts
            .AnyAsync(a => a.Id == transfer.SourceAccountId && a.OwnerId == callerId);

        var ownsDestination = await _db.Accounts
            .AnyAsync(a => a.Id == transfer.DestinationAccountId && a.OwnerId == callerId);

        if (!ownsSource && !ownsDestination)
            throw new ForbiddenException($"transfer '{id}'");

        return MapToResponse(transfer);
    }

    /// <summary>
    /// Called by TransferProcessorWorker for each Pending transfer.
    /// Balance debit + credit + status update committed atomically.
    /// Audit writes happen AFTER the business transaction commits.
    /// </summary>
    public async Task ProcessAsync(Guid transferId)
    {
        var transfer = await _db.Transfers.FindAsync(transferId);
        if (transfer is null || transfer.Status != TransferStatus.Pending) return;

        transfer.Status = TransferStatus.Processing;
        await _db.SaveChangesAsync();

        await _audit.LogAsync("Transfer", transfer.Id, "TransferProcessing", new
        {
            pickedUpAt = DateTimeOffset.UtcNow
        });

        try
        {
            var source = await LoadForUpdateAsync(transfer.SourceAccountId)
                ?? throw new AccountNotFoundException(transfer.SourceAccountId);

            var destination = await LoadForUpdateAsync(transfer.DestinationAccountId)
                ?? throw new AccountNotFoundException(transfer.DestinationAccountId);

            if (!source.IsActive)
                throw new AccountInactiveException(source.Id, "source");

            if (!destination.IsActive)
                throw new AccountInactiveException(destination.Id, "destination");

            if (source.Balance < transfer.SourceAmount)
                throw new InsufficientFundsException(source.Currency, source.Balance, transfer.SourceAmount);

            source.Balance      -= transfer.SourceAmount;
            destination.Balance += transfer.DestinationAmount;
            transfer.Status      = TransferStatus.Completed;
            transfer.ProcessedAt = DateTimeOffset.UtcNow;

            await _db.SaveChangesAsync();

            await _audit.LogAsync("Transfer", transfer.Id, "TransferCompleted", new
            {
                sourceAccountId         = transfer.SourceAccountId,
                destinationAccountId    = transfer.DestinationAccountId,
                currency                = transfer.Currency,
                amount                  = transfer.Amount,
                sourceAmount            = transfer.SourceAmount,
                destinationAmount       = transfer.DestinationAmount,
                conversionRate          = transfer.ConversionRate,
                sourceBalanceAfter      = source.Balance,
                destinationBalanceAfter = destination.Balance,
                narration               = transfer.Narration,
                processedAt             = transfer.ProcessedAt
            });

            await EnqueueWebhookDeliveriesAsync(transfer, "transfer.completed");
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            transfer.Status        = TransferStatus.Failed;
            transfer.FailureReason = ex.Message;
            transfer.ProcessedAt   = DateTimeOffset.UtcNow;
            await _db.SaveChangesAsync();

            await _audit.LogAsync("Transfer", transfer.Id, "TransferFailed", new
            {
                reason   = ex.Message,
                failedAt = transfer.ProcessedAt
            });

            await EnqueueWebhookDeliveriesAsync(transfer, "transfer.failed");
        }
    }

    /// <summary>
    /// Loads an account for mutation during transfer processing, taking a row lock to
    /// prevent two concurrent transfers from racing on the same account's balance.
    /// The locking syntax is provider-specific raw SQL (UPDLOCK on SQL Server, FOR UPDATE
    /// on Postgres) since neither EF Core nor LINQ has a portable way to express this.
    /// EF's InMemory provider (used by integration tests) can't execute *any* raw SQL —
    /// there's no real concurrency to guard against in a single-threaded test run anyway,
    /// so that path falls back to a plain query.
    /// </summary>
    private async Task<Account?> LoadForUpdateAsync(Guid accountId)
    {
        if (_db.Database.IsSqlServer())
        {
            return await _db.Accounts
                .FromSqlRaw("SELECT * FROM Accounts WITH (UPDLOCK) WHERE Id = {0}", accountId)
                .FirstOrDefaultAsync();
        }

        if (_db.Database.IsNpgsql())
        {
            // Postgres identifiers are case-sensitive when quoted, and EF Core creates
            // tables/columns using the exact PascalCase names from the model — so the
            // raw SQL here must quote them to match, unlike SQL Server's default
            // case-insensitive collation.
            return await _db.Accounts
                .FromSqlRaw("SELECT * FROM \"Accounts\" WHERE \"Id\" = {0} FOR UPDATE", accountId)
                .FirstOrDefaultAsync();
        }

        return await _db.Accounts.FirstOrDefaultAsync(a => a.Id == accountId);
    }

    private async Task EnqueueWebhookDeliveriesAsync(Transfer transfer, string eventName)
    {
        var subscriptions = await _db.WebhookSubscriptions
            .Where(w => w.AccountId == transfer.SourceAccountId && w.IsActive)
            .ToListAsync();

        if (subscriptions.Count == 0) return;

        var payload = System.Text.Json.JsonSerializer.Serialize(new
        {
            @event    = eventName,
            timestamp = DateTimeOffset.UtcNow,
            data      = new
            {
                id                = transfer.Id,
                status            = transfer.Status.ToString(),
                narration         = transfer.Narration,
                currency          = transfer.Currency,
                amount            = transfer.Amount,
                sourceAmount      = transfer.SourceAmount,
                destinationAmount = transfer.DestinationAmount,
                conversionRate    = transfer.ConversionRate,
                processedAt       = transfer.ProcessedAt
            }
        }, new System.Text.Json.JsonSerializerOptions
        {
            PropertyNamingPolicy = System.Text.Json.JsonNamingPolicy.CamelCase
        });

        foreach (var sub in subscriptions)
        {
            _auditDb.WebhookDeliveries.Add(new WebhookDelivery
            {
                Id                    = Guid.NewGuid(),
                WebhookSubscriptionId = sub.Id,
                TransferId            = transfer.Id,
                Payload               = payload,
                AttemptCount          = 0,
                Delivered             = false,
                CreatedAt             = DateTimeOffset.UtcNow
            });
        }

        await _auditDb.SaveChangesAsync();
    }

    private static TransferResponse MapToResponse(Transfer t) =>
        new(t.Id, t.IdempotencyKey, t.SourceAccountId, t.DestinationAccountId,
            t.Currency, t.Amount, t.SourceAmount, t.DestinationAmount,
            t.ConversionRate, t.Narration, t.Status.ToString(),
            t.FailureReason, t.CreatedAt, t.ProcessedAt);
}
