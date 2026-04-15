using CurrencyConverter.Domain;

namespace CurrencyConverter.Integration;

public interface IExchangeRateProvider
{
    Task<ExchangeRatesSnapshot> GetLatestRatesAsync(
        string baseCurrency,
        CancellationToken cancellationToken = default);
}
