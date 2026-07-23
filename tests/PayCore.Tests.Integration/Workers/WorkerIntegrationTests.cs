using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using PayCore.Api.Features.Transfers;
using PayCore.Api.Features.Transfers.Models;
using PayCore.Api.Infrastructure.Data;
using PayCore.Tests.Integration.Helpers;
using System.Net.Http.Json;
using System.Text.Json;
using Xunit;

namespace PayCore.Tests.Integration.Workers;

/// <summary>
/// Tests the TransferProcessorWorker end-to-end by directly calling
/// TransferService.ProcessAsync — the same code path the worker uses.
/// This verifies the full pipeline: DB reads, balance updates, status
/// transitions, and audit writes against the in-memory test database.
/// </summary>
public class WorkerIntegrationTests : IClassFixture<DatabaseFixture>
{
    // ReadFromJsonAsync<T>() with no options is case-SENSITIVE by default and
    // won't match this API's camelCase JSON output against PascalCase record
    // properties — every property would silently come back at its default
    // value (Guid.Empty, null, etc.) instead of throwing, which is worse.
    private static readonly JsonSerializerOptions JsonOpts =
        new(JsonSerializerDefaults.Web);

    private readonly DatabaseFixture _fixture;

    public WorkerIntegrationTests(DatabaseFixture fixture)
    {
        _fixture = fixture;
    }

    [Fact]
    public async Task ProcessAsync_PendingTransfer_CompletesAndUpdatesBalances()
    {
        var (srcId, destId, apiKey) = await SeedData.CreateAccountPairAsync(_fixture.Factory);
        var transfer = await InitiateTransferAsync(srcId, destId, "NGN", 10_000m, apiKey);

        await ProcessTransferAsync(transfer.Id);

        using var scope = _fixture.Factory.Services.CreateScope();
        var db          = scope.ServiceProvider.GetRequiredService<PayCoreDbContext>();

        var updated = await db.Transfers.FindAsync(transfer.Id);
        updated!.Status.Should().Be(TransferStatus.Completed);
        updated.ProcessedAt.Should().NotBeNull();

        var src = await db.Accounts.FindAsync(srcId);
        src!.Balance.Should().Be(490_000m); // 500k seeded − 10k
    }

    [Fact]
    public async Task ProcessAsync_InsufficientFunds_SetsStatusToFailed()
    {
        var (srcId, destId, apiKey) = await SeedData.CreateAccountPairAsync(_fixture.Factory);

        // Transfer more than the seeded 500k balance
        var transfer = await InitiateTransferAsync(srcId, destId, "NGN", 999_999m, apiKey);
        await ProcessTransferAsync(transfer.Id);

        using var scope = _fixture.Factory.Services.CreateScope();
        var db          = scope.ServiceProvider.GetRequiredService<PayCoreDbContext>();

        var updated = await db.Transfers.FindAsync(transfer.Id);
        updated!.Status.Should().Be(TransferStatus.Failed);
        updated.FailureReason.Should().NotBeNullOrEmpty();

        // Source balance must be unchanged
        var src = await db.Accounts.FindAsync(srcId);
        src!.Balance.Should().Be(500_000m);
    }

    [Fact]
    public async Task ProcessAsync_AlreadyCompleted_DoesNotReprocess()
    {
        var (srcId, destId, apiKey) = await SeedData.CreateAccountPairAsync(_fixture.Factory);
        var transfer = await InitiateTransferAsync(srcId, destId, "NGN", 5_000m, apiKey);

        // Process once — should complete
        await ProcessTransferAsync(transfer.Id);

        // Record balance after first processing
        using var scope1 = _fixture.Factory.Services.CreateScope();
        var db1          = scope1.ServiceProvider.GetRequiredService<PayCoreDbContext>();
        var balanceAfterFirst = (await db1.Accounts.FindAsync(srcId))!.Balance;

        // Attempt to process again — should be skipped
        await ProcessTransferAsync(transfer.Id);

        using var scope2 = _fixture.Factory.Services.CreateScope();
        var db2          = scope2.ServiceProvider.GetRequiredService<PayCoreDbContext>();
        var balanceAfterSecond = (await db2.Accounts.FindAsync(srcId))!.Balance;

        balanceAfterSecond.Should().Be(balanceAfterFirst);
    }

    [Fact]
    public async Task ProcessAsync_CrossCurrencyTransfer_BalancesComputedCorrectly()
    {
        // Create an NGN source and USD destination
        using var setupScope = _fixture.Factory.Services.CreateScope();
        var db               = setupScope.ServiceProvider.GetRequiredService<PayCoreDbContext>();

        using var client = _fixture.Factory.CreateClient();
        var srcResp = await client.PostAsJsonAsync("/api/accounts",
            new { ownerId = $"ngn-{Guid.NewGuid()}", currency = "NGN" });
        var src = await srcResp.Content.ReadFromJsonAsync<JsonElement>();
        Guid srcId       = Guid.Parse(src.GetProperty("id").GetString()!);
        string srcApiKey = src.GetProperty("apiKey").GetString()!;

        var destResp = await client.PostAsJsonAsync("/api/accounts",
            new { ownerId = $"usd-{Guid.NewGuid()}", currency = "USD" });
        var dest = await destResp.Content.ReadFromJsonAsync<JsonElement>();
        Guid destId = Guid.Parse(dest.GetProperty("id").GetString()!);

        // Seed balance
        var srcAccount = await db.Accounts.FindAsync(srcId);
        srcAccount!.Balance = 1_000_000m;
        await db.SaveChangesAsync();

        var transfer = await InitiateTransferAsync(srcId, destId, "NGN", 100_000m, srcApiKey);
        await ProcessTransferAsync(transfer.Id);

        using var verifyScope = _fixture.Factory.Services.CreateScope();
        var verifyDb          = verifyScope.ServiceProvider.GetRequiredService<PayCoreDbContext>();

        var updatedTransfer = await verifyDb.Transfers.FindAsync(transfer.Id);
        updatedTransfer!.Status.Should().Be(TransferStatus.Completed);
        updatedTransfer.ConversionRate.Should().NotBeNull().And.BeGreaterThan(0);

        var updatedDest = await verifyDb.Accounts.FindAsync(destId);
        updatedDest!.Balance.Should().BeGreaterThan(0);
        updatedDest.Balance.Should().BeLessThan(100_000m); // USD < NGN amount
    }

    // ── Helpers ───────────────────────────────────────────────────────────

    private async Task<TransferResponse> InitiateTransferAsync(
        Guid srcId, Guid destId, string currency, decimal amount, string apiKey)
    {
        using var client = SeedData.CreateAuthenticatedClient(_fixture.Factory, apiKey);
        var response = await client.PostAsJsonAsync("/api/transfers", new
        {
            idempotencyKey       = Guid.NewGuid().ToString(),
            sourceAccountId      = srcId,
            destinationAccountId = destId,
            currency,
            amount
        });
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<TransferResponse>(JsonOpts))!;
    }

    private async Task ProcessTransferAsync(Guid transferId)
    {
        using var scope = _fixture.Factory.Services.CreateScope();
        var transferSvc = scope.ServiceProvider.GetRequiredService<ITransferService>();
        await transferSvc.ProcessAsync(transferId);
    }
}
