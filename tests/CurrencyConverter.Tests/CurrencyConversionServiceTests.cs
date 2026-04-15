using CurrencyConverter.Domain;

namespace CurrencyConverter.Tests;

public sealed class CurrencyConversionServiceTests
{
    private readonly CurrencyConversionService _sut = new();

    private static ExchangeRatesSnapshot EurSnapshot() =>
        new(
            CurrencyConstants.DefaultBaseCurrency,
            new DateOnly(2024, 1, 15),
            new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase)
            {
                ["USD"] = 1.08m,
                ["GBP"] = 0.85m,
            });

    [Fact]
    public void Convert_same_currency_returns_amount()
    {
        var result = _sut.Convert(EurSnapshot(), 42m, "EUR", "eur");

        Assert.True(result.IsSuccess);
        Assert.Equal(42m, result.ConvertedAmount);
    }

    [Fact]
    public void Convert_from_base_to_quote_multiplies_rate()
    {
        var result = _sut.Convert(EurSnapshot(), 100m, "EUR", "USD");

        Assert.True(result.IsSuccess);
        Assert.Equal(108m, result.ConvertedAmount);
    }

    [Fact]
    public void Convert_from_quote_to_base_divides_rate()
    {
        var result = _sut.Convert(EurSnapshot(), 108m, "USD", "EUR");

        Assert.True(result.IsSuccess);
        Assert.Equal(100m, result.ConvertedAmount);
    }

    [Fact]
    public void Convert_cross_via_base()
    {
        var result = _sut.Convert(EurSnapshot(), 100m, "USD", "GBP");

        Assert.True(result.IsSuccess);
        var expected = 100m / 1.08m * 0.85m;
        Assert.Equal(expected, result.ConvertedAmount);
    }

    [Theory]
    [InlineData("TRY")]
    [InlineData("PLN")]
    [InlineData("THB")]
    [InlineData("MXN")]
    public void Convert_rejects_excluded_currencies(string code)
    {
        var result = _sut.Convert(EurSnapshot(), 10m, code, "USD");

        Assert.False(result.IsSuccess);
        Assert.Equal(ConversionErrorCodes.ExcludedCurrency, result.ErrorCode);
    }

    [Fact]
    public void Convert_rejects_non_positive_amount()
    {
        var result = _sut.Convert(EurSnapshot(), 0m, "EUR", "USD");

        Assert.False(result.IsSuccess);
        Assert.Equal(ConversionErrorCodes.InvalidAmount, result.ErrorCode);
    }

    [Fact]
    public void Convert_rejects_unknown_currency()
    {
        var result = _sut.Convert(EurSnapshot(), 10m, "EUR", "CHF");

        Assert.False(result.IsSuccess);
        Assert.Equal(ConversionErrorCodes.UnknownCurrency, result.ErrorCode);
    }
}
