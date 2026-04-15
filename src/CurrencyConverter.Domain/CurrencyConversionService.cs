namespace CurrencyConverter.Domain;

/// <summary>
/// Pure conversion and validation (no I/O). Rates follow Frankfurter: value is units of quote per 1 base.
/// </summary>
public sealed class CurrencyConversionService
{
    public CurrencyConversionResult Convert(
        ExchangeRatesSnapshot snapshot,
        decimal amount,
        string fromCurrency,
        string toCurrency)
    {
        if (amount <= 0)
            return Fail(ConversionErrorCodes.InvalidAmount, "Amount must be greater than zero.");

        string from;
        string to;
        try
        {
            from = CurrencyNormalizer.Normalize(fromCurrency);
            to = CurrencyNormalizer.Normalize(toCurrency);
        }
        catch (ArgumentException ex)
        {
            return Fail(ConversionErrorCodes.InvalidCurrencyCode, ex.Message);
        }

        if (ExcludedCurrencies.IsExcluded(from) || ExcludedCurrencies.IsExcluded(to))
            return Fail(ConversionErrorCodes.ExcludedCurrency, "One or more currencies are not supported.");

        if (from == to)
            return new CurrencyConversionResult(true, amount, null, null);

        var baseCur = CurrencyNormalizer.Normalize(snapshot.BaseCurrency);

        if (!IsKnownCurrency(snapshot, baseCur, from))
            return Fail(ConversionErrorCodes.UnknownCurrency, $"Unknown or missing rate for '{from}'.");

        if (!IsKnownCurrency(snapshot, baseCur, to))
            return Fail(ConversionErrorCodes.UnknownCurrency, $"Unknown or missing rate for '{to}'.");

        var valueInBase = ToBase(amount, from, baseCur, snapshot.Rates);
        var converted = FromBase(valueInBase, to, baseCur, snapshot.Rates);

        return new CurrencyConversionResult(true, converted, null, null);
    }

    private static bool IsKnownCurrency(ExchangeRatesSnapshot snapshot, string baseCur, string currency) =>
        currency == baseCur || snapshot.Rates.ContainsKey(currency);

    private static decimal ToBase(
        decimal amount,
        string from,
        string baseCur,
        IReadOnlyDictionary<string, decimal> rates)
    {
        if (from == baseCur)
            return amount;

        var rate = rates[from];
        if (rate <= 0)
            throw new InvalidOperationException($"Invalid non-positive rate for '{from}'.");

        return amount / rate;
    }

    private static decimal FromBase(
        decimal amountInBase,
        string to,
        string baseCur,
        IReadOnlyDictionary<string, decimal> rates)
    {
        if (to == baseCur)
            return amountInBase;

        var rate = rates[to];
        if (rate <= 0)
            throw new InvalidOperationException($"Invalid non-positive rate for '{to}'.");

        return amountInBase * rate;
    }

    private static CurrencyConversionResult Fail(string code, string message) =>
        new(false, null, code, message);
}
