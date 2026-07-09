using PayCore.Api.Infrastructure.Exceptions;

namespace PayCore.Api.Features.Transfers.ExchangeRates;

public interface IExchangeRateService
{
    /// <summary>
    /// Returns the exchange rate from <paramref name="fromCurrency"/> to
    /// <paramref name="toCurrency"/>. Returns 1.0 when currencies are equal.
    /// Throws <see cref="UnsupportedCurrencyPairException"/> for unknown pairs.
    /// </summary>
    Task<decimal> GetRateAsync(string fromCurrency, string toCurrency);
}

/// <summary>
/// Stub implementation backed by a hardcoded rate table.
/// Registered in DI for development and testing.
/// Swap for a real HTTP provider implementation without changing
/// any consuming code — the interface is the seam.
/// </summary>
public class StubExchangeRateService : IExchangeRateService
{
    // Base rates: 1 unit of key currency = value USD
    private static readonly Dictionary<string, decimal> _usdRates = new(StringComparer.OrdinalIgnoreCase)
    {
        ["USD"] = 1.0000m,
        ["NGN"] = 0.00065m,   // 1 NGN ≈ 0.00065 USD  (i.e. 1 USD ≈ 1538 NGN)
        ["GBP"] = 1.2700m,
        ["EUR"] = 1.0900m,
        ["GHS"] = 0.0680m,
        ["KES"] = 0.0077m,
    };

    public Task<decimal> GetRateAsync(string fromCurrency, string toCurrency)
    {
        if (string.Equals(fromCurrency, toCurrency, StringComparison.OrdinalIgnoreCase))
            return Task.FromResult(1.0m);

        if (!_usdRates.TryGetValue(fromCurrency, out var fromUsd))
            throw new UnsupportedCurrencyPairException(fromCurrency, toCurrency);

        if (!_usdRates.TryGetValue(toCurrency, out var toUsd))
            throw new UnsupportedCurrencyPairException(fromCurrency, toCurrency);

        // Cross rate via USD: from → USD → to
        var rate = fromUsd / toUsd;
        return Task.FromResult(Math.Round(rate, 6));
    }
}
