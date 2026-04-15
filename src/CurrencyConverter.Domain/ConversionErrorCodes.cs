namespace CurrencyConverter.Domain;

/// <summary>Stable API/domain error codes returned to clients and used in logs.</summary>
public static class ConversionErrorCodes
{
    public const string InvalidAmount = "INVALID_AMOUNT";
    public const string InvalidCurrencyCode = "INVALID_CURRENCY_CODE";
    public const string ExcludedCurrency = "EXCLUDED_CURRENCY";
    public const string UnknownCurrency = "UNKNOWN_CURRENCY";
    public const string ConversionFailed = "CONVERSION_FAILED";
}
