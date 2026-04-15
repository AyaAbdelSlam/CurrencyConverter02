namespace CurrencyConverter.Domain;

public sealed record CurrencyConversionResult(
    bool IsSuccess,
    decimal? ConvertedAmount,
    string? ErrorCode,
    string? ErrorMessage);
