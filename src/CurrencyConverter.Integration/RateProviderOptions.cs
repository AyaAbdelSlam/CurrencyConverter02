namespace CurrencyConverter.Integration;

public sealed class RateProviderOptions
{
    public const string SectionName = "RateProvider";

    /// <summary>InMemory | Frankfurter (Frankfurter HTTP not implemented in this scaffold).</summary>
    public string Active { get; set; } = RateProviderNames.InMemory;
}
