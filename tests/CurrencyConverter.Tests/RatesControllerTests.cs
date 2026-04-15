using System.Net;
using System.Text.Json;
using CurrencyConverter.Api.Controllers;
using CurrencyConverter.Domain;
using CurrencyConverter.Integration;
using Microsoft.AspNetCore.Mvc;

namespace CurrencyConverter.Tests;

/// <summary>
/// Exercises <see cref="RatesController"/> action methods with fake rate providers.
/// Authorization is not executed here (no filter pipeline); JWT/RBAC belongs in integration tests.
/// </summary>
public sealed class RatesControllerTests
{
    [Fact]
    public async Task GetLatest_returns_ok_with_snapshot_payload()
    {
        var snapshot = new ExchangeRatesSnapshot(
            CurrencyConstants.DefaultBaseCurrency,
            new DateOnly(2024, 3, 1),
            new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase) { ["USD"] = 1.1m });
        var sut = new RatesController(new FakeLatestRates(snapshot), new FakeHistoryQuery());

        var result = await sut.GetLatest(null, CancellationToken.None);

        var ok = Assert.IsType<OkObjectResult>(result);
        Assert.NotNull(ok.Value);
        using var doc = JsonDocument.Parse(JsonSerializer.Serialize(ok.Value));
        var root = doc.RootElement;
        Assert.Equal(CurrencyConstants.DefaultBaseCurrency, root.GetProperty("BaseCurrency").GetString());
        Assert.Equal("2024-03-01", root.GetProperty("Date").GetString());
        Assert.Equal(1.1m, root.GetProperty("rates").GetProperty("USD").GetDecimal());
    }

    [Fact]
    public async Task GetLatest_passes_resolved_base_currency_to_provider()
    {
        string? seenBase = null;
        var snapshot = new ExchangeRatesSnapshot(
            "GBP",
            new DateOnly(2024, 1, 10),
            new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase) { ["EUR"] = 1.2m });
        var latest = new FakeLatestRates((b, _) =>
        {
            seenBase = b;
            return Task.FromResult(snapshot);
        });
        var sut = new RatesController(latest, new FakeHistoryQuery());

        _ = await sut.GetLatest("gbp", CancellationToken.None);

        Assert.Equal("gbp", seenBase, StringComparer.Ordinal);
    }

    [Fact]
    public async Task GetLatest_argument_exception_returns_bad_request()
    {
        var latest = new FakeLatestRates((_, _) => throw new ArgumentException("bad base"));
        var sut = new RatesController(latest, new FakeHistoryQuery());

        var result = await sut.GetLatest(null, CancellationToken.None);

        var bad = Assert.IsType<BadRequestObjectResult>(result);
        Assert.Contains("bad base", JsonSerializer.Serialize(bad.Value));
    }

    [Fact]
    public async Task GetLatest_invalid_operation_returns_bad_request()
    {
        var latest = new FakeLatestRates((_, _) => throw new InvalidOperationException("unsupported"));
        var sut = new RatesController(latest, new FakeHistoryQuery());

        var result = await sut.GetLatest(null, CancellationToken.None);

        var bad = Assert.IsType<BadRequestObjectResult>(result);
        Assert.Contains("unsupported", JsonSerializer.Serialize(bad.Value));
    }

    [Fact]
    public async Task GetLatest_http_request_exception_returns_502()
    {
        var latest = new FakeLatestRates((_, _) => throw new HttpRequestException("timeout"));
        var sut = new RatesController(latest, new FakeHistoryQuery());

        var result = await sut.GetLatest(null, CancellationToken.None);

        var status = Assert.IsType<ObjectResult>(result);
        Assert.Equal((int)HttpStatusCode.BadGateway, status.StatusCode);
    }

    [Fact]
    public async Task GetHistory_returns_ok_with_paged_payload()
    {
        var from = new DateOnly(2024, 1, 1);
        var to = new DateOnly(2024, 1, 3);
        var paged = new PagedHistoricalRates
        {
            Base = CurrencyConstants.DefaultBaseCurrency,
            From = from,
            To = to,
            Page = 1,
            PageSize = 31,
            TotalDays = 3,
            Items = new List<HistoricalRateDay>
            {
                new() { Date = from, Rates = new Dictionary<string, decimal> { ["USD"] = 1.0m } },
            },
        };
        var sut = new RatesController(new FakeLatestRates(StaticEurSnapshot()), new FakeHistoryQuery(paged));

        var result = await sut.GetHistory(from, to, null, 1, 31, CancellationToken.None);

        var ok = Assert.IsType<OkObjectResult>(result);
        var body = Assert.IsType<PagedHistoricalRates>(ok.Value);
        Assert.Equal(3, body.TotalDays);
        Assert.Single(body.Items);
    }

    [Fact]
    public async Task GetHistory_argument_out_of_range_returns_bad_request()
    {
        var history = new FakeHistoryQuery(
            (_, _, _, _, _, _) => throw new ArgumentOutOfRangeException("pageSize", "too big"));
        var sut = new RatesController(new FakeLatestRates(StaticEurSnapshot()), history);

        var result = await sut.GetHistory(
            new DateOnly(2024, 1, 1),
            new DateOnly(2024, 1, 2),
            null,
            1,
            999,
            CancellationToken.None);

        var bad = Assert.IsType<BadRequestObjectResult>(result);
        Assert.Contains("too big", JsonSerializer.Serialize(bad.Value));
    }

    [Fact]
    public async Task GetHistory_http_request_exception_returns_502()
    {
        var history = new FakeHistoryQuery(
            (_, _, _, _, _, _) => throw new HttpRequestException("upstream"));
        var sut = new RatesController(new FakeLatestRates(StaticEurSnapshot()), history);

        var result = await sut.GetHistory(
            new DateOnly(2024, 1, 1),
            new DateOnly(2024, 1, 2),
            null,
            1,
            10,
            CancellationToken.None);

        var status = Assert.IsType<ObjectResult>(result);
        Assert.Equal((int)HttpStatusCode.BadGateway, status.StatusCode);
    }

    private static ExchangeRatesSnapshot StaticEurSnapshot() =>
        new(
            CurrencyConstants.DefaultBaseCurrency,
            new DateOnly(2024, 6, 1),
            new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase) { ["USD"] = 1.05m });

    private sealed class FakeLatestRates : IExchangeRateProvider
    {
        private readonly Func<string, CancellationToken, Task<ExchangeRatesSnapshot>> _handler;

        public FakeLatestRates(ExchangeRatesSnapshot snapshot)
            : this((_, _) => Task.FromResult(snapshot))
        {
        }

        public FakeLatestRates(Func<string, CancellationToken, Task<ExchangeRatesSnapshot>> handler) =>
            _handler = handler;

        public Task<ExchangeRatesSnapshot> GetLatestRatesAsync(string baseCurrency, CancellationToken cancellationToken = default) =>
            _handler(baseCurrency, cancellationToken);
    }

    private sealed class FakeHistoryQuery : IHistoricalExchangeRatesQuery
    {
        private readonly Func<DateOnly, DateOnly, string, int, int, CancellationToken, Task<PagedHistoricalRates>> _handler;

        public FakeHistoryQuery(PagedHistoricalRates? fixedResult = null)
            : this((from, to, b, p, ps, ct) =>
                Task.FromResult(
                    fixedResult
                    ?? new PagedHistoricalRates
                    {
                        Base = b,
                        From = from,
                        To = to,
                        Page = p,
                        PageSize = ps,
                        TotalDays = 0,
                        Items = Array.Empty<HistoricalRateDay>(),
                    }))
        {
        }

        public FakeHistoryQuery(
            Func<DateOnly, DateOnly, string, int, int, CancellationToken, Task<PagedHistoricalRates>> handler) =>
            _handler = handler;

        public Task<PagedHistoricalRates> GetPagedAsync(
            DateOnly from,
            DateOnly to,
            string baseCurrency,
            int page,
            int pageSize,
            CancellationToken cancellationToken = default) =>
            _handler(from, to, baseCurrency, page, pageSize, cancellationToken);
    }
}
