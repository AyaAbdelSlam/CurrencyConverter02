using Microsoft.Extensions.Options;

namespace CurrencyConverter.Integration;

public sealed class CurrencyProviderFactory : ICurrencyProviderFactory
{
    private readonly InMemoryExchangeRateProvider _memory;
    private readonly FrankfurterExchangeRateProvider _frankfurter;
    private readonly IOptions<RateProviderOptions> _options;

    public CurrencyProviderFactory(
        InMemoryExchangeRateProvider memory,
        FrankfurterExchangeRateProvider frankfurter,
        IOptions<RateProviderOptions> options)
    {
        _memory = memory;
        _frankfurter = frankfurter;
        _options = options;
    }

    public IExchangeRateProvider Create(string? providerName)
    {
        var name = string.IsNullOrWhiteSpace(providerName)
            ? _options.Value.Active
            : providerName.Trim();

        return name.Equals(RateProviderNames.Frankfurter, StringComparison.OrdinalIgnoreCase)
            ? _frankfurter
            : _memory;
    }
}
