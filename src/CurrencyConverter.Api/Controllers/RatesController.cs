using CurrencyConverter.Domain;
using CurrencyConverter.Integration;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CurrencyConverter.Api.Controllers;

[ApiController]
[Authorize(Policy = AuthPolicies.RatesRead)]
[Route("api/v1/[controller]")]
public sealed class RatesController : ControllerBase
{
    private readonly IExchangeRateProvider _latestRates;
    private readonly IHistoricalExchangeRatesQuery _history;

    public RatesController(
        IExchangeRateProvider latestRates,
        IHistoricalExchangeRatesQuery history)
    {
        _latestRates = latestRates;
        _history = history;
    }

    [HttpGet("latest")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status502BadGateway)]
    public async Task<IActionResult> GetLatest(
        [FromQuery(Name = "base")] string? @base = CurrencyConstants.DefaultBaseCurrency,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var snapshot = await _latestRates
                .GetLatestRatesAsync(@base ?? CurrencyConstants.DefaultBaseCurrency, cancellationToken)
                .ConfigureAwait(false);
            return Ok(
                new
                {
                    snapshot.BaseCurrency,
                    snapshot.Date,
                    rates = snapshot.Rates,
                });
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
        catch (HttpRequestException ex)
        {
            return StatusCode(
                StatusCodes.Status502BadGateway,
                new { message = "Upstream Frankfurter request failed.", detail = ex.Message });
        }
    }

    [HttpGet("history")]
    [ProducesResponseType(typeof(PagedHistoricalRates), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status502BadGateway)]
    public async Task<IActionResult> GetHistory(
        [FromQuery] DateOnly from,
        [FromQuery] DateOnly to,
        [FromQuery(Name = "base")] string? @base = CurrencyConstants.DefaultBaseCurrency,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 31,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var result = await _history
                .GetPagedAsync(from, to, @base ?? CurrencyConstants.DefaultBaseCurrency, page, pageSize, cancellationToken)
                .ConfigureAwait(false);
            return Ok(result);
        }
        catch (ArgumentOutOfRangeException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
        catch (HttpRequestException ex)
        {
            return StatusCode(
                StatusCodes.Status502BadGateway,
                new { message = "Upstream Frankfurter request failed.", detail = ex.Message });
        }
    }
}
