namespace CurrencyConverter.Integration;

/// <summary>
/// Named rate providers and the typed HTTP client name for Frankfurter (must match AddHttpClient registration).
/// </summary>
public static class RateProviderNames
{
    public const string Frankfurter = "Frankfurter";
    public const string InMemory = "InMemory";
}
