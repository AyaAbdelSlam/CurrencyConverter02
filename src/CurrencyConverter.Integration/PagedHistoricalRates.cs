namespace CurrencyConverter.Integration;

public sealed class HistoricalRateDay
{
    public DateOnly Date { get; init; }
    public IReadOnlyDictionary<string, decimal> Rates { get; init; } = new Dictionary<string, decimal>();
}

public sealed class PagedHistoricalRates
{
    public string Base { get; init; } = string.Empty;
    public DateOnly From { get; init; }
    public DateOnly To { get; init; }
    public int Page { get; init; }
    public int PageSize { get; init; }
    public int TotalDays { get; init; }
    public IReadOnlyList<HistoricalRateDay> Items { get; init; } = Array.Empty<HistoricalRateDay>();
}
