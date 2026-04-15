using System.Globalization;
using System.Net.Http.Json;
using CurrencyConverter.Domain;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CurrencyConverter.Integration;

public sealed class FrankfurterHistoricalExchangeRatesQuery : IHistoricalExchangeRatesQuery
{
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly IMemoryCache _cache;
    private readonly IOptions<FrankfurterOptions> _options;
    private readonly ILogger<FrankfurterHistoricalExchangeRatesQuery> _logger;

    public FrankfurterHistoricalExchangeRatesQuery(
        IHttpClientFactory httpClientFactory,
        IMemoryCache cache,
        IOptions<FrankfurterOptions> options,
        ILogger<FrankfurterHistoricalExchangeRatesQuery> logger)
    {
        _httpClientFactory = httpClientFactory;
        _cache = cache;
        _options = options;
        _logger = logger;
    }

    public async Task<PagedHistoricalRates> GetPagedAsync(
        DateOnly from,
        DateOnly to,
        string baseCurrency,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default)
    {
        var baseCur = CurrencyNormalizer.Normalize(baseCurrency);
        if (ExcludedCurrencies.IsExcluded(baseCur))
            throw new InvalidOperationException($"Base currency '{baseCur}' is not supported.");

        if (from > to)
            throw new ArgumentException("'from' must be on or before 'to'.", nameof(from));

        var spanDays = to.DayNumber - from.DayNumber + 1;
        if (spanDays > _options.Value.MaxHistorySpanDays)
        {
            throw new ArgumentOutOfRangeException(
                nameof(to),
                $"Date range must not exceed {_options.Value.MaxHistorySpanDays} days.");
        }

        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, _options.Value.MaxPageSize);

        var seriesCacheKey = $"frankfurter:series:{baseCur}:{from:O}:{to:O}";
        if (!_cache.TryGetValue(seriesCacheKey, out IReadOnlyList<HistoricalRateDay>? allDays) || allDays is null)
        {
            allDays = await FetchSeriesAsync(from, to, baseCur, cancellationToken).ConfigureAwait(false);
            _cache.Set(
                seriesCacheKey,
                allDays,
                new MemoryCacheEntryOptions
                {
                    AbsoluteExpirationRelativeToNow = TimeSpan.FromSeconds(
                        Math.Max(60, _options.Value.HistoryCacheSeconds)),
                });
        }

        var total = allDays.Count;
        var skip = (page - 1) * pageSize;
        List<HistoricalRateDay> items;
        if (skip >= total)
            items = new List<HistoricalRateDay>();
        else
            items = allDays.Skip(skip).Take(pageSize).ToList();

        return new PagedHistoricalRates
        {
            Base = baseCur,
            From = from,
            To = to,
            Page = page,
            PageSize = pageSize,
            TotalDays = total,
            Items = items,
        };
    }

    private async Task<IReadOnlyList<HistoricalRateDay>> FetchSeriesAsync(
        DateOnly from,
        DateOnly to,
        string baseCur,
        CancellationToken cancellationToken)
    {
        var client = _httpClientFactory.CreateClient(RateProviderNames.Frankfurter);
        var fmt = DateTimeFormatInfo.InvariantInfo;
        var path =
            $"{from.ToString("yyyy-MM-dd", fmt)}..{to.ToString("yyyy-MM-dd", fmt)}?base={Uri.EscapeDataString(baseCur)}";

        using var response = await client.GetAsync(path, cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            var body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            _logger.LogWarning(
                "Frankfurter time series failed: {Status} {Body}",
                (int)response.StatusCode,
                body);
            response.EnsureSuccessStatusCode();
        }

        var dto = await response.Content.ReadFromJsonAsync<FrankfurterTimeSeriesDto>(cancellationToken: cancellationToken)
            .ConfigureAwait(false)
            ?? throw new InvalidOperationException("Frankfurter returned an empty time-series payload.");

        var days = new List<HistoricalRateDay>();
        var series = dto.Rates ?? new Dictionary<string, Dictionary<string, decimal>>(StringComparer.OrdinalIgnoreCase);
        foreach (var (dateKey, rates) in series.OrderBy(kv => kv.Key, StringComparer.Ordinal))
        {
            if (!DateOnly.TryParse(dateKey, CultureInfo.InvariantCulture, DateTimeStyles.None, out var day))
                continue;

            var filtered = ExchangeRateSanitizer.RemoveExcluded(
                rates ?? new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase));
            days.Add(new HistoricalRateDay { Date = day, Rates = filtered });
        }

        _logger.LogInformation(
            "Frankfurter time series loaded for base {Base} with {Count} days",
            baseCur,
            days.Count);

        return days;
    }
}
