namespace CurrencyConverter.Domain;

/// <param name="BaseCurrency">Snapshot base (e.g. EUR).</param>
/// <param name="Date">Rate date.</param>
/// <param name="Rates">Units of each currency per 1 <see cref="BaseCurrency"/> (Frankfurter shape).</param>
public sealed record ExchangeRatesSnapshot(
    string BaseCurrency,
    DateOnly Date,
    IReadOnlyDictionary<string, decimal> Rates);
