using System.Net.Http.Json;
using CurrencyConverter.Domain;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CurrencyConverter.Integration;

/// <summary>
/// Fetches latest rates from Frankfurter v1, applies caching and removes excluded currencies.
/// </summary>
public sealed class FrankfurterExchangeRateProvider : IExchangeRateProvider
{
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly IMemoryCache _cache;
    private readonly IOptions<FrankfurterOptions> _options;
    private readonly ILogger<FrankfurterExchangeRateProvider> _logger;

    public FrankfurterExchangeRateProvider(
        IHttpClientFactory httpClientFactory,
        IMemoryCache cache,
        IOptions<FrankfurterOptions> options,
        ILogger<FrankfurterExchangeRateProvider> logger)
    {
        _httpClientFactory = httpClientFactory;
        _cache = cache;
        _options = options;
        _logger = logger;
    }

    public async Task<ExchangeRatesSnapshot> GetLatestRatesAsync(
        string baseCurrency,
        CancellationToken cancellationToken = default)
    {
        var baseCur = CurrencyNormalizer.Normalize(baseCurrency);
        if (ExcludedCurrencies.IsExcluded(baseCur))
            throw new InvalidOperationException($"Base currency '{baseCur}' is not supported.");

        var cacheKey = $"frankfurter:latest:{baseCur}";
        if (_cache.TryGetValue(cacheKey, out ExchangeRatesSnapshot? cached) && cached is not null)
        {
            _logger.LogDebug("Frankfurter latest cache hit for base {Base}", baseCur);
            return cached;
        }

        var client = _httpClientFactory.CreateClient(RateProviderNames.Frankfurter);
        var requestUri = $"latest?base={Uri.EscapeDataString(baseCur)}";
        using var response = await client.GetAsync(requestUri, cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            var body = await response.Content.ReadAsStringAsync(cancellationToken);
            _logger.LogWarning(
                "Frankfurter latest failed: {Status} {Body}",
                (int)response.StatusCode,
                body);
            response.EnsureSuccessStatusCode();
        }

        var dto = await response.Content.ReadFromJsonAsync<FrankfurterLatestDto>(
            cancellationToken: cancellationToken)
            ?? throw new InvalidOperationException("Frankfurter returned an empty latest payload.");

        var filtered = ExchangeRateSanitizer.RemoveExcluded(
            dto.Rates ?? new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase));
        var snapshot = new ExchangeRatesSnapshot(
            CurrencyNormalizer.Normalize(dto.Base),
            dto.Date,
            filtered);

        _cache.Set(
            cacheKey,
            snapshot,
            new MemoryCacheEntryOptions
            {
                AbsoluteExpirationRelativeToNow = TimeSpan.FromSeconds(
                    Math.Max(30, _options.Value.LatestCacheSeconds)),
            });

        _logger.LogInformation(
            "Frankfurter latest loaded for base {Base} as of {Date}",
            snapshot.BaseCurrency,
            snapshot.Date);

        return snapshot;
    }
}
