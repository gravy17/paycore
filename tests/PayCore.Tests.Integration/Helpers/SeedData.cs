using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using PayCore.Api.Features.Accounts.Models;
using PayCore.Api.Features.Transfers.Models;
using PayCore.Api.Infrastructure.Data;
using System.Net.Http.Json;
using System.Text.Json;

namespace PayCore.Tests.Integration.Helpers;

public static class SeedData
{
    /// <summary>
    /// Creates an account via the API and returns the account ID and its API key.
    /// The API key is used to authenticate subsequent requests as this owner.
    /// </summary>
    public static async Task<(Guid accountId, string apiKey)> CreateAccountAsync(
        WebApplicationFactory<Program> factory,
        string currency = "NGN")
    {
        var client   = factory.CreateClient();
        var response = await client.PostAsJsonAsync("/api/accounts", new
        {
            ownerId  = $"owner-{Guid.NewGuid()}",
            currency
        });
        response.EnsureSuccessStatusCode();

        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        var id     = Guid.Parse(body.GetProperty("id").GetString()!);
        var apiKey = body.GetProperty("apiKey").GetString()!;

        return (id, apiKey);
    }

    /// <summary>
    /// Creates two accounts (same currency by default) and seeds the source with a balance.
    /// Returns both account IDs and the source account's API key.
    /// </summary>
    public static async Task<(Guid srcId, Guid destId, string srcApiKey)> CreateAccountPairAsync(
        WebApplicationFactory<Program> factory,
        string srcCurrency  = "NGN",
        string destCurrency = "NGN",
        decimal srcBalance  = 500_000m)
    {
        var (srcId, srcApiKey) = await CreateAccountAsync(factory, srcCurrency);
        var (destId, _)        = await CreateAccountAsync(factory, destCurrency);

        // Seed source balance directly via DB access — bypasses the funding
        // endpoint (which is Dev/Staging-gated) so this helper works in any environment.
        using var scope   = factory.Services.CreateScope();
        var db            = scope.ServiceProvider.GetRequiredService<PayCoreDbContext>();
        var srcAccount    = await db.Accounts.FindAsync(srcId);
        srcAccount!.Balance = srcBalance;
        await db.SaveChangesAsync();

        return (srcId, destId, srcApiKey);
    }

    /// <summary>Returns an HttpClient pre-configured with the given API key.</summary>
    public static HttpClient CreateAuthenticatedClient(
        WebApplicationFactory<Program> factory, string apiKey)
    {
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Add("Authorization", $"ApiKey {apiKey}");
        return client;
    }

    /// <summary>Seeds a completed transfer directly in the DB for filter/list tests.</summary>
    public static async Task<Transfer> SeedCompletedTransferAsync(
        WebApplicationFactory<Program> factory, Guid sourceId, Guid destinationId)
    {
        using var scope = factory.Services.CreateScope();
        var db          = scope.ServiceProvider.GetRequiredService<PayCoreDbContext>();

        var transfer = new Transfer
        {
            Id                      = Guid.NewGuid(),
            IdempotencyKey          = Guid.NewGuid().ToString(),
            IdempotencyKeyExpiresAt = DateTimeOffset.UtcNow.AddHours(24),
            SourceAccountId         = sourceId,
            DestinationAccountId    = destinationId,
            Currency                = "NGN",
            Amount                  = 10_000m,
            SourceAmount            = 10_000m,
            DestinationAmount       = 10_000m,
            Narration               = "Seed completed transfer",
            Status                  = TransferStatus.Completed,
            CreatedAt               = DateTimeOffset.UtcNow.AddMinutes(-5),
            ProcessedAt             = DateTimeOffset.UtcNow.AddMinutes(-4)
        };

        db.Transfers.Add(transfer);
        await db.SaveChangesAsync();
        return transfer;
    }
}
