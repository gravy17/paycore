using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Moq;
using PayCore.Api.Features.Accounts;
using PayCore.Api.Features.Accounts.Models;
using PayCore.Api.Features.Transfers;
using PayCore.Api.Features.Transfers.ExchangeRates;
using PayCore.Api.Features.Transfers.Models;
using PayCore.Api.Infrastructure.Audit;
using PayCore.Api.Infrastructure.Data;
using PayCore.Api.Infrastructure.Exceptions;
using Xunit;

namespace PayCore.Tests.Unit.Transfers;

/// <summary>
/// Unit tests for TransferService using EF Core InMemory databases.
/// These cover all business rules without touching real SQL Server.
/// </summary>
public class TransferServiceTests : IDisposable
{
    private readonly PayCoreDbContext _db;
    private readonly AuditDbContext _auditDb;
    private readonly Mock<IAuditService> _auditMock = new();
    private readonly IExchangeRateService _rates = new StubExchangeRateService();
    private readonly TransferService _sut;

    public TransferServiceTests()
    {
        var payCoreOpts = new DbContextOptionsBuilder<PayCoreDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;

        var auditOpts = new DbContextOptionsBuilder<AuditDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;

        _db      = new PayCoreDbContext(payCoreOpts);
        _auditDb = new AuditDbContext(auditOpts);
        _sut     = new TransferService(_db, _auditDb, _auditMock.Object, _rates);
    }

    // ── InitiateAsync ─────────────────────────────────────────────────────

    [Fact]
    public async Task InitiateAsync_ValidRequest_ReturnsPendingTransfer()
    {
        var (src, dest) = await SeedAccountPairAsync("NGN", "NGN");

        var (response, isNew) = await _sut.InitiateAsync(new CreateTransferRequest(
            Guid.NewGuid().ToString(), src.Id, dest.Id, "NGN", 1000m), src.OwnerId);

        isNew.Should().BeTrue();
        response.Status.Should().Be("Pending");
        response.Amount.Should().Be(1000m);
    }

    [Fact]
    public async Task InitiateAsync_DuplicateKeyWithinExpiry_ReturnsExistingTransfer()
    {
        var (src, dest) = await SeedAccountPairAsync("NGN", "NGN");
        var key = Guid.NewGuid().ToString();

        var (first, _)   = await _sut.InitiateAsync(new CreateTransferRequest(
            key, src.Id, dest.Id, "NGN", 500m), src.OwnerId);
        var (second, isNew) = await _sut.InitiateAsync(new CreateTransferRequest(
            key, src.Id, dest.Id, "NGN", 500m), src.OwnerId);

        isNew.Should().BeFalse();
        second.Id.Should().Be(first.Id);
    }

    [Fact]
    public async Task InitiateAsync_ExpiredIdempotencyKey_ThrowsIdempotencyKeyExpiredException()
    {
        var (src, dest) = await SeedAccountPairAsync("NGN", "NGN");
        var key = Guid.NewGuid().ToString();

        // Insert an already-expired transfer directly
        _db.Transfers.Add(new Transfer
        {
            Id                      = Guid.NewGuid(),
            IdempotencyKey          = key,
            IdempotencyKeyExpiresAt = DateTimeOffset.UtcNow.AddHours(-1), // expired
            SourceAccountId         = src.Id,
            DestinationAccountId    = dest.Id,
            Currency                = "NGN",
            Amount                  = 100m,
            SourceAmount            = 100m,
            DestinationAmount       = 100m,
            Narration               = "old",
            CreatedAt               = DateTimeOffset.UtcNow.AddHours(-25)
        });
        await _db.SaveChangesAsync();

        var act = () => _sut.InitiateAsync(new CreateTransferRequest(
            key, src.Id, dest.Id, "NGN", 100m), src.OwnerId);

        await act.Should().ThrowAsync<IdempotencyKeyExpiredException>();
    }

    [Fact]
    public void CreateTransferRequestValidator_SelfTransfer_FailsValidation()
    {
        // Self-transfer is rejected by CreateTransferRequestValidator before the
        // request ever reaches TransferService — the service has no such check
        // itself, so this rule is tested at the layer that actually enforces it.
        // (End-to-end behavior is covered by TransfersControllerTests.Create_SelfTransfer_Returns422.)
        var accountId = Guid.NewGuid();
        var validator = new CreateTransferRequestValidator();

        var result = validator.Validate(new CreateTransferRequest(
            Guid.NewGuid().ToString(), accountId, accountId, "NGN", 100m));

        result.IsValid.Should().BeFalse();
        result.Errors.Should().Contain(e => e.PropertyName == "DestinationAccountId");
    }

    [Fact]
    public async Task InitiateAsync_InactiveSourceAccount_ThrowsAccountInactiveException()
    {
        var (src, dest) = await SeedAccountPairAsync("NGN", "NGN");
        src.IsActive = false;
        await _db.SaveChangesAsync();

        var act = () => _sut.InitiateAsync(new CreateTransferRequest(
            Guid.NewGuid().ToString(), src.Id, dest.Id, "NGN", 100m), src.OwnerId);

        await act.Should().ThrowAsync<AccountInactiveException>();
    }

    [Fact]
    public async Task InitiateAsync_InactiveDestinationAccount_ThrowsAccountInactiveException()
    {
        var (src, dest) = await SeedAccountPairAsync("NGN", "NGN");
        dest.IsActive = false;
        await _db.SaveChangesAsync();

        var act = () => _sut.InitiateAsync(new CreateTransferRequest(
            Guid.NewGuid().ToString(), src.Id, dest.Id, "NGN", 100m), src.OwnerId);

        await act.Should().ThrowAsync<AccountInactiveException>();
    }

    [Fact]
    public async Task InitiateAsync_CrossCurrency_ComputesConversionAmounts()
    {
        var (src, dest) = await SeedAccountPairAsync("NGN", "USD");

        var (response, _) = await _sut.InitiateAsync(new CreateTransferRequest(
            Guid.NewGuid().ToString(), src.Id, dest.Id, "NGN", 10_000m), src.OwnerId);

        response.ConversionRate.Should().NotBeNull().And.BeGreaterThan(0);
        response.SourceAmount.Should().Be(10_000m);       // NGN → NGN: 1:1
        response.DestinationAmount.Should().BeGreaterThan(0).And.BeLessThan(response.SourceAmount);
    }

    [Fact]
    public async Task InitiateAsync_UnknownSourceAccount_ThrowsAccountNotFoundException()
    {
        var (_, dest) = await SeedAccountPairAsync("NGN", "NGN");

        var act = () => _sut.InitiateAsync(new CreateTransferRequest(
            Guid.NewGuid().ToString(), Guid.NewGuid(), dest.Id, "NGN", 100m), "owner-src");

        await act.Should().ThrowAsync<AccountNotFoundException>();
    }

    // ── ProcessAsync ──────────────────────────────────────────────────────

    [Fact]
    public async Task ProcessAsync_SufficientFunds_CompletesAndUpdatesBalances()
    {
        var (src, dest) = await SeedAccountPairAsync("NGN", "NGN", srcBalance: 50_000m);
        var transfer    = await SeedPendingTransferAsync(src.Id, dest.Id, "NGN", 10_000m);

        await _sut.ProcessAsync(transfer.Id);

        var updatedSrc  = await _db.Accounts.FindAsync(src.Id);
        var updatedDest = await _db.Accounts.FindAsync(dest.Id);
        updatedSrc!.Balance.Should().Be(40_000m);
        updatedDest!.Balance.Should().BeGreaterThan(0);
        transfer.Status.Should().Be(TransferStatus.Completed);
        transfer.ProcessedAt.Should().NotBeNull();
    }

    [Fact]
    public async Task ProcessAsync_InsufficientFunds_SetsStatusToFailed()
    {
        var (src, dest) = await SeedAccountPairAsync("NGN", "NGN", srcBalance: 100m);
        var transfer    = await SeedPendingTransferAsync(src.Id, dest.Id, "NGN", 50_000m);

        await _sut.ProcessAsync(transfer.Id);

        transfer.Status.Should().Be(TransferStatus.Failed);
        transfer.FailureReason.Should().NotBeNullOrEmpty();
    }

    [Fact]
    public async Task ProcessAsync_SourceDeactivatedSinceInitiation_SetsStatusToFailed()
    {
        var (src, dest) = await SeedAccountPairAsync("NGN", "NGN", srcBalance: 50_000m);
        var transfer    = await SeedPendingTransferAsync(src.Id, dest.Id, "NGN", 1_000m);

        // Deactivate after initiation — worker validates at processing time
        src.IsActive = false;
        await _db.SaveChangesAsync();

        await _sut.ProcessAsync(transfer.Id);

        transfer.Status.Should().Be(TransferStatus.Failed);
    }

    [Fact]
    public async Task ProcessAsync_AlreadyCompletedTransfer_SkipsReprocessing()
    {
        var (src, dest) = await SeedAccountPairAsync("NGN", "NGN", srcBalance: 50_000m);
        var transfer    = await SeedPendingTransferAsync(src.Id, dest.Id, "NGN", 1_000m);

        transfer.Status = TransferStatus.Completed;
        await _db.SaveChangesAsync();

        await _sut.ProcessAsync(transfer.Id); // should be a no-op

        // Balance unchanged — processing was skipped
        var updatedSrc = await _db.Accounts.FindAsync(src.Id);
        updatedSrc!.Balance.Should().Be(50_000m);
    }

    [Fact]
    public async Task ProcessAsync_AuditLogWritten_AfterCompletion()
    {
        var (src, dest) = await SeedAccountPairAsync("NGN", "NGN", srcBalance: 50_000m);
        var transfer    = await SeedPendingTransferAsync(src.Id, dest.Id, "NGN", 1_000m);

        await _sut.ProcessAsync(transfer.Id);

        _auditMock.Verify(a => a.LogAsync(
            "Transfer", transfer.Id, "TransferCompleted", It.IsAny<object>()),
            Times.Once);
    }

    [Fact]
    public async Task ProcessAsync_AuditLogWritten_AfterFailure()
    {
        var (src, dest) = await SeedAccountPairAsync("NGN", "NGN", srcBalance: 10m);
        var transfer    = await SeedPendingTransferAsync(src.Id, dest.Id, "NGN", 50_000m);

        await _sut.ProcessAsync(transfer.Id);

        _auditMock.Verify(a => a.LogAsync(
            "Transfer", transfer.Id, "TransferFailed", It.IsAny<object>()),
            Times.Once);
    }

    // ── Helpers ───────────────────────────────────────────────────────────

    private async Task<(Account src, Account dest)> SeedAccountPairAsync(
        string srcCurrency, string destCurrency, decimal srcBalance = 100_000m)
    {
        var src = new Account
        {
            Id        = Guid.NewGuid(),
            OwnerId   = "owner-src",
            Currency  = srcCurrency,
            Balance   = srcBalance,
            IsActive  = true,
            CreatedAt = DateTimeOffset.UtcNow
        };
        var dest = new Account
        {
            Id        = Guid.NewGuid(),
            OwnerId   = "owner-dest",
            Currency  = destCurrency,
            Balance   = 0,
            IsActive  = true,
            CreatedAt = DateTimeOffset.UtcNow
        };

        _db.Accounts.AddRange(src, dest);
        await _db.SaveChangesAsync();
        return (src, dest);
    }

    private async Task<Transfer> SeedPendingTransferAsync(
        Guid srcId, Guid destId, string currency, decimal amount)
    {
        var transfer = new Transfer
        {
            Id                      = Guid.NewGuid(),
            IdempotencyKey          = Guid.NewGuid().ToString(),
            IdempotencyKeyExpiresAt = DateTimeOffset.UtcNow.AddHours(24),
            SourceAccountId         = srcId,
            DestinationAccountId    = destId,
            Currency                = currency,
            Amount                  = amount,
            SourceAmount            = amount,
            DestinationAmount       = amount,
            Narration               = "Test transfer",
            Status                  = TransferStatus.Pending,
            CreatedAt               = DateTimeOffset.UtcNow
        };

        _db.Transfers.Add(transfer);
        await _db.SaveChangesAsync();
        return transfer;
    }

    public void Dispose()
    {
        _db.Dispose();
        _auditDb.Dispose();
    }
}
