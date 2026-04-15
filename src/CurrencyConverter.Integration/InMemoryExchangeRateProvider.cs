using CurrencyConverter.Domain;

namespace CurrencyConverter.Integration;

/// <summary>
/// Deterministic rates for local dev and happy-path demos (EUR base).
/// </summary>
public sealed class InMemoryExchangeRateProvider : IExchangeRateProvider
{
    private static readonly IReadOnlyDictionary<string, decimal> EurRates =
        new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase)
        {
            ["USD"] = 1.08m,
            ["GBP"] = 0.85m,
            ["JPY"] = 160m,
        };

    public Task<ExchangeRatesSnapshot> GetLatestRatesAsync(
        string baseCurrency,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var normalized = baseCurrency.Trim().ToUpperInvariant();
        if (normalized != CurrencyConstants.DefaultBaseCurrency)
        {
            // Minimal scaffold: only EUR-based snapshot; real impl would re-base via Frankfurter.
            throw new NotSupportedException(
                "In-memory provider only supports EUR as base in this scaffold. Use Frankfurter when implemented.");
        }

        var snapshot = new ExchangeRatesSnapshot(
            CurrencyConstants.DefaultBaseCurrency,
            DateOnly.FromDateTime(DateTime.UtcNow),
            EurRates);
        return Task.FromResult(snapshot);
    }
}
