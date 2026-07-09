using FluentAssertions;
using PayCore.Tests.Integration.Helpers;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Xunit;

namespace PayCore.Tests.Integration.Accounts;

public class AccountsControllerTests : IClassFixture<DatabaseFixture>
{
    private readonly DatabaseFixture _fixture;

    public AccountsControllerTests(DatabaseFixture fixture) => _fixture = fixture;

    // ── POST /api/accounts ────────────────────────────────────────────────

    [Fact]
    public async Task Create_ValidRequest_Returns201WithApiKey()
    {
        var client   = _fixture.Factory.CreateClient();
        var response = await client.PostAsJsonAsync("/api/accounts",
            new { ownerId = "owner-create-test", currency = "NGN" });

        response.StatusCode.Should().Be(HttpStatusCode.Created);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        body.GetProperty("id").GetString().Should().NotBeNullOrEmpty();
        body.GetProperty("apiKey").GetString().Should().NotBeNullOrEmpty();
        body.GetProperty("balance").GetDecimal().Should().Be(0);
    }

    [Fact]
    public async Task Create_InvalidCurrency_Returns422()
    {
        var client   = _fixture.Factory.CreateClient();
        var response = await client.PostAsJsonAsync("/api/accounts",
            new { ownerId = "owner-x", currency = "INVALID" });

        response.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
    }

    // ── GET /api/accounts/{id} ────────────────────────────────────────────

    [Fact]
    public async Task GetById_Owner_Returns200()
    {
        var (id, apiKey) = await SeedData.CreateAccountAsync(_fixture.Factory);
        var client       = SeedData.CreateAuthenticatedClient(_fixture.Factory, apiKey);

        var response = await client.GetAsync($"/api/accounts/{id}");
        response.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task GetById_NoApiKey_Returns401()
    {
        var (id, _) = await SeedData.CreateAccountAsync(_fixture.Factory);
        var client  = _fixture.Factory.CreateClient();

        var response = await client.GetAsync($"/api/accounts/{id}");
        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task GetById_WrongOwner_Returns403()
    {
        var (id, _)           = await SeedData.CreateAccountAsync(_fixture.Factory);
        var (_, otherApiKey)  = await SeedData.CreateAccountAsync(_fixture.Factory);
        var client            = SeedData.CreateAuthenticatedClient(_fixture.Factory, otherApiKey);

        var response = await client.GetAsync($"/api/accounts/{id}");
        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task GetById_UnknownId_Returns404()
    {
        var (_, apiKey) = await SeedData.CreateAccountAsync(_fixture.Factory);
        var client      = SeedData.CreateAuthenticatedClient(_fixture.Factory, apiKey);

        var response = await client.GetAsync($"/api/accounts/{Guid.NewGuid()}");
        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    // ── PATCH /api/accounts/{id} ──────────────────────────────────────────

    [Fact]
    public async Task Deactivate_Owner_Returns200WithIsActiveFalse()
    {
        var (id, apiKey) = await SeedData.CreateAccountAsync(_fixture.Factory);
        var client       = SeedData.CreateAuthenticatedClient(_fixture.Factory, apiKey);

        var response = await client.PatchAsJsonAsync($"/api/accounts/{id}",
            new { isActive = false });

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        body.GetProperty("isActive").GetBoolean().Should().BeFalse();
    }

    [Fact]
    public async Task Deactivate_WrongOwner_Returns403()
    {
        var (id, _)          = await SeedData.CreateAccountAsync(_fixture.Factory);
        var (_, otherApiKey) = await SeedData.CreateAccountAsync(_fixture.Factory);
        var client           = SeedData.CreateAuthenticatedClient(_fixture.Factory, otherApiKey);

        var response = await client.PatchAsJsonAsync($"/api/accounts/{id}",
            new { isActive = false });

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Deactivate_AlreadyInactive_Returns422()
    {
        var (id, apiKey) = await SeedData.CreateAccountAsync(_fixture.Factory);
        var client       = SeedData.CreateAuthenticatedClient(_fixture.Factory, apiKey);

        await client.PatchAsJsonAsync($"/api/accounts/{id}", new { isActive = false });
        var response = await client.PatchAsJsonAsync($"/api/accounts/{id}", new { isActive = false });

        response.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
    }

    // ── GET /api/accounts/{id}/transfers ──────────────────────────────────

    [Fact]
    public async Task GetTransfers_Owner_Returns200PagedResult()
    {
        var (srcId, destId, apiKey) = await SeedData.CreateAccountPairAsync(_fixture.Factory);
        await SeedData.SeedCompletedTransferAsync(_fixture.Factory, srcId, destId);
        var client = SeedData.CreateAuthenticatedClient(_fixture.Factory, apiKey);

        var response = await client.GetAsync($"/api/accounts/{srcId}/transfers");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        body.GetProperty("total").GetInt32().Should().BeGreaterThan(0);
    }

    [Fact]
    public async Task GetTransfers_WrongOwner_Returns403()
    {
        var (srcId, _, _)    = await SeedData.CreateAccountPairAsync(_fixture.Factory);
        var (_, otherApiKey) = await SeedData.CreateAccountAsync(_fixture.Factory);
        var client           = SeedData.CreateAuthenticatedClient(_fixture.Factory, otherApiKey);

        var response = await client.GetAsync($"/api/accounts/{srcId}/transfers");
        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task GetTransfers_FilterByStatus_ReturnsFiltered()
    {
        var (srcId, destId, apiKey) = await SeedData.CreateAccountPairAsync(_fixture.Factory);
        await SeedData.SeedCompletedTransferAsync(_fixture.Factory, srcId, destId);
        var client = SeedData.CreateAuthenticatedClient(_fixture.Factory, apiKey);

        var response = await client.GetAsync(
            $"/api/accounts/{srcId}/transfers?status=Completed");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        body.GetProperty("total").GetInt32().Should().Be(1);
    }
}
