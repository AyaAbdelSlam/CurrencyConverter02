namespace CurrencyConverter.Api.Models;

public sealed class ConvertRequest
{
    public string From { get; set; } = string.Empty;
    public string To { get; set; } = string.Empty;
    public decimal Amount { get; set; }
}
