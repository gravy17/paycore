using FluentAssertions;
using PayCore.Tests.Integration.Helpers;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Xunit;

namespace PayCore.Tests.Integration.Transfers;

public class TransfersControllerTests : IClassFixture<DatabaseFixture>
{
    private readonly DatabaseFixture _fixture;

    public TransfersControllerTests(DatabaseFixture fixture) => _fixture = fixture;

    // ── POST /api/transfers ───────────────────────────────────────────────

    [Fact]
    public async Task Create_ValidRequest_Returns202()
    {
        var (srcId, destId, apiKey) = await SeedData.CreateAccountPairAsync(_fixture.Factory);
        var client = SeedData.CreateAuthenticatedClient(_fixture.Factory, apiKey);

        var response = await client.PostAsJsonAsync("/api/transfers", new
        {
            idempotencyKey       = Guid.NewGuid().ToString(),
            sourceAccountId      = srcId,
            destinationAccountId = destId,
            currency             = "NGN",
            amount               = 1000m
        });

        response.StatusCode.Should().Be(HttpStatusCode.Accepted);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        body.GetProperty("status").GetString().Should().Be("Pending");
    }

    [Fact]
    public async Task Create_DuplicateKey_Returns200WithSameTransfer()
    {
        var (srcId, destId, apiKey) = await SeedData.CreateAccountPairAsync(_fixture.Factory);
        var client = SeedData.CreateAuthenticatedClient(_fixture.Factory, apiKey);
        var key    = Guid.NewGuid().ToString();

        var payload = new
        {
            idempotencyKey       = key,
            sourceAccountId      = srcId,
            destinationAccountId = destId,
            currency             = "NGN",
            amount               = 1000m
        };

        var first  = await client.PostAsJsonAsync("/api/transfers", payload);
        var second = await client.PostAsJsonAsync("/api/transfers", payload);

        second.StatusCode.Should().Be(HttpStatusCode.OK);
        var firstId  = (await first.Content.ReadFromJsonAsync<JsonElement>())
                        .GetProperty("id").GetString();
        var secondId = (await second.Content.ReadFromJsonAsync<JsonElement>())
                        .GetProperty("id").GetString();
        secondId.Should().Be(firstId);
    }

    [Fact]
    public async Task Create_NoApiKey_Returns401()
    {
        var (srcId, destId, _) = await SeedData.CreateAccountPairAsync(_fixture.Factory);
        var client = _fixture.Factory.CreateClient();

        var response = await client.PostAsJsonAsync("/api/transfers", new
        {
            idempotencyKey       = Guid.NewGuid().ToString(),
            sourceAccountId      = srcId,
            destinationAccountId = destId,
            currency             = "NGN",
            amount               = 1000m
        });

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Create_WrongOwner_Returns403()
    {
        var (srcId, destId, _) = await SeedData.CreateAccountPairAsync(_fixture.Factory);
        var (_, otherApiKey)   = await SeedData.CreateAccountAsync(_fixture.Factory);
        var client = SeedData.CreateAuthenticatedClient(_fixture.Factory, otherApiKey);

        var response = await client.PostAsJsonAsync("/api/transfers", new
        {
            idempotencyKey       = Guid.NewGuid().ToString(),
            sourceAccountId      = srcId,
            destinationAccountId = destId,
            currency             = "NGN",
            amount               = 1000m
        });

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Create_SelfTransfer_Returns422()
    {
        var (srcId, _, apiKey) = await SeedData.CreateAccountPairAsync(_fixture.Factory);
        var client = SeedData.CreateAuthenticatedClient(_fixture.Factory, apiKey);

        var response = await client.PostAsJsonAsync("/api/transfers", new
        {
            idempotencyKey       = Guid.NewGuid().ToString(),
            sourceAccountId      = srcId,
            destinationAccountId = srcId,
            currency             = "NGN",
            amount               = 1000m
        });

        response.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
    }

    [Fact]
    public async Task Create_MissingFields_Returns422WithFieldErrors()
    {
        var (_, apiKey) = await SeedData.CreateAccountAsync(_fixture.Factory);
        var client = SeedData.CreateAuthenticatedClient(_fixture.Factory, apiKey);

        var response = await client.PostAsJsonAsync("/api/transfers", new { });

        response.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        body.TryGetProperty("errors", out _).Should().BeTrue();
    }

    // ── GET /api/transfers/{id} ───────────────────────────────────────────

    [Fact]
    public async Task GetById_SourceOwner_Returns200()
    {
        var (srcId, destId, apiKey) = await SeedData.CreateAccountPairAsync(_fixture.Factory);
        var client   = SeedData.CreateAuthenticatedClient(_fixture.Factory, apiKey);
        var transfer = await SeedData.SeedCompletedTransferAsync(_fixture.Factory, srcId, destId);

        var response = await client.GetAsync($"/api/transfers/{transfer.Id}");
        response.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task GetById_ThirdParty_Returns403()
    {
        var (srcId, destId, _) = await SeedData.CreateAccountPairAsync(_fixture.Factory);
        var (_, thirdApiKey)   = await SeedData.CreateAccountAsync(_fixture.Factory);
        var client   = SeedData.CreateAuthenticatedClient(_fixture.Factory, thirdApiKey);
        var transfer = await SeedData.SeedCompletedTransferAsync(_fixture.Factory, srcId, destId);

        var response = await client.GetAsync($"/api/transfers/{transfer.Id}");
        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task GetById_UnknownId_Returns404()
    {
        var (_, apiKey) = await SeedData.CreateAccountAsync(_fixture.Factory);
        var client = SeedData.CreateAuthenticatedClient(_fixture.Factory, apiKey);

        var response = await client.GetAsync($"/api/transfers/{Guid.NewGuid()}");
        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }
}
