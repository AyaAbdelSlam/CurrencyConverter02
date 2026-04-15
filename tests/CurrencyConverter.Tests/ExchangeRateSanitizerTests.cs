using CurrencyConverter.Domain;

namespace CurrencyConverter.Tests;

public sealed class ExchangeRateSanitizerTests
{
    [Fact]
    public void RemoveExcluded_strips_configured_currencies()
    {
        var input = new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase)
        {
            ["USD"] = 1.1m,
            ["TRY"] = 40m,
            ["PLN"] = 4m,
            ["GBP"] = 0.85m,
        };

        var result = ExchangeRateSanitizer.RemoveExcluded(input);

        Assert.Equal(2, result.Count);
        Assert.Contains("USD", result.Keys);
        Assert.Contains("GBP", result.Keys);
        Assert.DoesNotContain("TRY", result.Keys);
        Assert.DoesNotContain("PLN", result.Keys);
    }
}
