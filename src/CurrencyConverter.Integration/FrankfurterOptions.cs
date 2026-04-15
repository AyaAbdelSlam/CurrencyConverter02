namespace CurrencyConverter.Integration;

public sealed class FrankfurterOptions
{
    public const string SectionName = "Frankfurter";

    /// <summary>Frankfurter v1 base URL, e.g. https://api.frankfurter.dev/v1/</summary>
    public string BaseUrl { get; set; } = "https://api.frankfurter.dev/v1/";

    /// <summary>Optional; reserved for proxies/self-hosted instances that require a key.</summary>
    public string? ApiKey { get; set; }

    public int TimeoutSeconds { get; set; } = 60;

    /// <summary>Cache TTL for latest rates.</summary>
    public int LatestCacheSeconds { get; set; } = 3600;

    /// <summary>Cache TTL for a full time-series response (before pagination).</summary>
    public int HistoryCacheSeconds { get; set; } = 900;

    /// <summary>Maximum inclusive span (to - from + 1) allowed for history requests.</summary>
    public int MaxHistorySpanDays { get; set; } = 366;

    public int MaxPageSize { get; set; } = 100;
}
