namespace CurrencyConverter.Domain;

public static class CurrencyNormalizer
{
    public static string Normalize(string currencyCode)
    {
        if (string.IsNullOrWhiteSpace(currencyCode))
            throw new ArgumentException("Currency code is required.", nameof(currencyCode));

        var trimmed = currencyCode.Trim();
        if (trimmed.Length != 3)
            throw new ArgumentException("Currency code must be ISO 4217 length 3.", nameof(currencyCode));

        return trimmed.ToUpperInvariant();
    }
}
