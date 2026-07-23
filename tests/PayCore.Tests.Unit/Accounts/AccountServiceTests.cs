using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Moq;
using PayCore.Api.Features.Accounts;
using PayCore.Api.Features.Accounts.Models;
using PayCore.Api.Infrastructure.Audit;
using PayCore.Api.Infrastructure.Auth;
using PayCore.Api.Infrastructure.Data;
using PayCore.Api.Infrastructure.Exceptions;
using Xunit;

namespace PayCore.Tests.Unit.Accounts;

public class AccountServiceTests : IDisposable
{
    private readonly PayCoreDbContext _db;
    private readonly Mock<IAuditService> _auditMock = new();
    private readonly Mock<IApiKeyService> _apiKeysMock = new();
    private readonly AccountService _sut;

    public AccountServiceTests()
    {
        var opts = new DbContextOptionsBuilder<PayCoreDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;

        _apiKeysMock.Setup(a => a.GenerateAsync(It.IsAny<string>()))
            .ReturnsAsync("test-api-key");

        _db  = new PayCoreDbContext(opts);
        _sut = new AccountService(_db, _auditMock.Object, _apiKeysMock.Object);
    }

    [Fact]
    public async Task CreateAsync_ValidRequest_ReturnsAccountWithZeroBalance()
    {
        var result = await _sut.CreateAsync(new CreateAccountRequest("owner-1", "NGN"));

        result.Balance.Should().Be(0);
        result.IsActive.Should().BeTrue();
        result.Currency.Should().Be("NGN");
        result.OwnerId.Should().Be("owner-1");
    }

    [Fact]
    public async Task CreateAsync_CurrencyNormalisedToUppercase()
    {
        var result = await _sut.CreateAsync(new CreateAccountRequest("owner-2", "usd"));
        result.Currency.Should().Be("USD");
    }

    [Fact]
    public async Task CreateAsync_WritesAuditLog()
    {
        await _sut.CreateAsync(new CreateAccountRequest("owner-3", "GBP"));

        _auditMock.Verify(a => a.LogAsync(
            "Account", It.IsAny<Guid>(), "AccountCreated", It.IsAny<object>()),
            Times.Once);
    }

    [Fact]
    public async Task GetByIdAsync_ExistingAccount_ReturnsAccount()
    {
        var created = await _sut.CreateAsync(new CreateAccountRequest("owner-4", "EUR"));
        var result  = await _sut.GetByIdAsync(created.Id, created.OwnerId);

        result.Id.Should().Be(created.Id);
    }

    [Fact]
    public async Task GetByIdAsync_UnknownId_ThrowsAccountNotFoundException()
    {
        var act = () => _sut.GetByIdAsync(Guid.NewGuid(), "irrelevant-caller");
        await act.Should().ThrowAsync<AccountNotFoundException>();
    }

    [Fact]
    public async Task DeactivateAsync_ActiveAccount_SetsIsActiveFalse()
    {
        var created = await _sut.CreateAsync(new CreateAccountRequest("owner-5", "NGN"));
        var result  = await _sut.DeactivateAsync(created.Id, created.OwnerId);

        result.IsActive.Should().BeFalse();
    }

    [Fact]
    public async Task DeactivateAsync_AlreadyInactive_ThrowsAccountAlreadyInactiveException()
    {
        var created = await _sut.CreateAsync(new CreateAccountRequest("owner-6", "NGN"));
        await _sut.DeactivateAsync(created.Id, created.OwnerId);

        var act = () => _sut.DeactivateAsync(created.Id, created.OwnerId);
        await act.Should().ThrowAsync<AccountAlreadyInactiveException>();
    }

    [Fact]
    public async Task DeactivateAsync_UnknownId_ThrowsAccountNotFoundException()
    {
        var act = () => _sut.DeactivateAsync(Guid.NewGuid(), "irrelevant-caller");
        await act.Should().ThrowAsync<AccountNotFoundException>();
    }

    [Fact]
    public async Task DeactivateAsync_WritesAuditLog()
    {
        var created = await _sut.CreateAsync(new CreateAccountRequest("owner-7", "NGN"));
        await _sut.DeactivateAsync(created.Id, created.OwnerId);

        _auditMock.Verify(a => a.LogAsync(
            "Account", created.Id, "AccountDeactivated", It.IsAny<object>()),
            Times.Once);
    }

    [Fact]
    public async Task GetTransfersAsync_UnknownAccount_ThrowsAccountNotFoundException()
    {
        var act = () => _sut.GetTransfersAsync(Guid.NewGuid(), new TransferFilterParams(), "irrelevant-caller");
        await act.Should().ThrowAsync<AccountNotFoundException>();
    }

    [Fact]
    public async Task GetTransfersAsync_NoTransfers_ReturnsEmptyPagedResult()
    {
        var created = await _sut.CreateAsync(new CreateAccountRequest("owner-8", "NGN"));
        var result  = await _sut.GetTransfersAsync(created.Id, new TransferFilterParams(), created.OwnerId);

        result.Total.Should().Be(0);
        result.Items.Should().BeEmpty();
    }

    public void Dispose() => _db.Dispose();
}
