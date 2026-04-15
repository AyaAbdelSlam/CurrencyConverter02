namespace CurrencyConverter.Domain;

/// <summary>
/// Currencies that must be rejected per product rules (BambooCard brief).
/// </summary>
public static class ExcludedCurrencies
{
    public static readonly HashSet<string> Codes = new(StringComparer.OrdinalIgnoreCase)
    {
        "TRY", "PLN", "THB", "MXN",
    };

    public static bool IsExcluded(string currencyCode) =>
        Codes.Contains(Normalize(currencyCode));

    private static string Normalize(string code) => code.Trim().ToUpperInvariant();
}
