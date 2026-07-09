using FluentAssertions;
using PayCore.Api.Features.Transfers.ExchangeRates;
using PayCore.Api.Infrastructure.Exceptions;
using Xunit;

namespace PayCore.Tests.Unit.Transfers;

public class StubExchangeRateServiceTests
{
    private readonly StubExchangeRateService _sut = new();

    [Fact]
    public async Task GetRate_SameCurrency_ReturnsOne()
    {
        var rate = await _sut.GetRateAsync("NGN", "NGN");
        rate.Should().Be(1.0m);
    }

    [Fact]
    public async Task GetRate_KnownPair_ReturnsPositiveRate()
    {
        var rate = await _sut.GetRateAsync("USD", "NGN");
        rate.Should().BeGreaterThan(0);
    }

    [Fact]
    public async Task GetRate_ReversePair_IsInverseOfForwardRate()
    {
        var forward = await _sut.GetRateAsync("USD", "NGN");
        var reverse = await _sut.GetRateAsync("NGN", "USD");

        // forward * reverse ≈ 1 (allowing for rounding)
        (forward * reverse).Should().BeApproximately(1m, precision: 0.001m);
    }

    [Fact]
    public async Task GetRate_CaseInsensitive_ReturnsRate()
    {
        var rate = await _sut.GetRateAsync("usd", "ngn");
        rate.Should().BeGreaterThan(0);
    }

    [Fact]
    public async Task GetRate_UnsupportedFromCurrency_ThrowsUnsupportedCurrencyPairException()
    {
        var act = () => _sut.GetRateAsync("XYZ", "USD");
        await act.Should().ThrowAsync<UnsupportedCurrencyPairException>();
    }

    [Fact]
    public async Task GetRate_UnsupportedToCurrency_ThrowsUnsupportedCurrencyPairException()
    {
        var act = () => _sut.GetRateAsync("USD", "XYZ");
        await act.Should().ThrowAsync<UnsupportedCurrencyPairException>();
    }
}
