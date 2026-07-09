namespace PayCore.Api.Features.Transfers;

/// <summary>
/// Generates human-readable transfer descriptions.
/// Caller-supplied narrations are preserved as-is.
/// Cross-currency transfers include both denominations in the default.
/// </summary>
public static class NarrationGenerator
{
    public static string Generate(
        string? callerNarration,
        string currency,
        decimal amount,
        Guid sourceAccountId,
        Guid destinationAccountId,
        string? sourceCurrency    = null,
        decimal? sourceAmount     = null)
    {
        if (!string.IsNullOrWhiteSpace(callerNarration))
            return callerNarration;

        var src  = sourceAccountId.ToString()[..8];
        var dest = destinationAccountId.ToString()[..8];

        // Cross-currency: include both denominations
        if (sourceCurrency is not null
            && sourceAmount.HasValue
            && !string.Equals(sourceCurrency, currency, StringComparison.OrdinalIgnoreCase))
        {
            return $"Transfer of {currency} {amount:N2} ({sourceCurrency} {sourceAmount.Value:N2}) " +
                   $"from account {src}... to account {dest}...";
        }

        return $"Transfer of {currency} {amount:N2} from account {src}... to account {dest}...";
    }
}
