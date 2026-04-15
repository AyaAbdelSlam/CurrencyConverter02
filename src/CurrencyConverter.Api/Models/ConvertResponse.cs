namespace CurrencyConverter.Api.Models;

public sealed class ConvertResponse
{
    public string From { get; init; } = string.Empty;
    public string To { get; init; } = string.Empty;
    public decimal Amount { get; init; }
    public decimal ConvertedAmount { get; init; }
    public string Base { get; init; } = string.Empty;
    public DateOnly AsOf { get; init; }
}
