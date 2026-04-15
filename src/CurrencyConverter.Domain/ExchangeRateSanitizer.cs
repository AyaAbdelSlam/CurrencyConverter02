namespace CurrencyConverter.Domain;

/// <summary>
/// Removes excluded currencies (TRY, PLN, THB, MXN) from rate dictionaries returned to clients.
/// </summary>
public static class ExchangeRateSanitizer
{
    public static Dictionary<string, decimal> RemoveExcluded(IReadOnlyDictionary<string, decimal> rates)
    {
        var result = new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase);
        foreach (var kv in rates)
        {
            if (ExcludedCurrencies.IsExcluded(kv.Key))
                continue;
            result[kv.Key] = kv.Value;
        }

        return result;
    }
}
