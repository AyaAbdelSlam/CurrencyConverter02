namespace CurrencyConverter.Integration;

public interface IHistoricalExchangeRatesQuery
{
    Task<PagedHistoricalRates> GetPagedAsync(
        DateOnly from,
        DateOnly to,
        string baseCurrency,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default);
}
