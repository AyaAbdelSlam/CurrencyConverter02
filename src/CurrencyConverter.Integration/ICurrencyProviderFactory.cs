namespace CurrencyConverter.Integration;

/// <summary>
/// Selects a rate provider implementation (extensible for multiple vendors).
/// </summary>
public interface ICurrencyProviderFactory
{
    IExchangeRateProvider Create(string? providerName);
}
