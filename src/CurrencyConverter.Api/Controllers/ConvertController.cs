using CurrencyConverter.Api.Models;
using CurrencyConverter.Domain;
using CurrencyConverter.Integration;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CurrencyConverter.Api.Controllers;

[ApiController]
[Authorize(Policy = AuthPolicies.Convert)]
[Route("api/v1/[controller]")]
public sealed class ConvertController : ControllerBase
{
    private readonly ICurrencyProviderFactory _providerFactory;
    private readonly CurrencyConversionService _conversion;

    public ConvertController(
        ICurrencyProviderFactory providerFactory,
        CurrencyConversionService conversion)
    {
        _providerFactory = providerFactory;
        _conversion = conversion;
    }

    [HttpPost]
    [ProducesResponseType(typeof(ConvertResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status501NotImplemented)]
    [ProducesResponseType(StatusCodes.Status502BadGateway)]
    public async Task<IActionResult> Post([FromBody] ConvertRequest request, CancellationToken cancellationToken)
    {
        if (request is null)
            return BadRequest();

        try
        {
            var fromN = CurrencyNormalizer.Normalize(request.From);
            var toN = CurrencyNormalizer.Normalize(request.To);
            if (ExcludedCurrencies.IsExcluded(fromN) || ExcludedCurrencies.IsExcluded(toN))
            {
                return BadRequest(
                    new
                    {
                        code = ConversionErrorCodes.ExcludedCurrency,
                        message = "One or more currencies are not supported.",
                    });
            }
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { code = ConversionErrorCodes.InvalidCurrencyCode, message = ex.Message });
        }

        IExchangeRateProvider provider;
        try
        {
            provider = _providerFactory.Create(null);
        }
        catch (Exception ex)
        {
            return Problem(detail: ex.Message, statusCode: StatusCodes.Status500InternalServerError);
        }

        ExchangeRatesSnapshot snapshot;
        try
        {
            snapshot = await provider
                .GetLatestRatesAsync(CurrencyConstants.DefaultBaseCurrency, cancellationToken)
                .ConfigureAwait(false);
        }
        catch (NotImplementedException ex)
        {
            return Problem(
                title: "Rate provider not implemented",
                detail: ex.Message,
                statusCode: StatusCodes.Status501NotImplemented);
        }
        catch (NotSupportedException ex)
        {
            return BadRequest(new { error = ex.Message });
        }
        catch (HttpRequestException ex)
        {
            return StatusCode(
                StatusCodes.Status502BadGateway,
                new { message = "Upstream rate request failed.", detail = ex.Message });
        }

        var result = _conversion.Convert(snapshot, request.Amount, request.From, request.To);
        if (!result.IsSuccess)
            return MapDomainFailure(result);

        var response = new ConvertResponse
        {
            From = request.From.Trim().ToUpperInvariant(),
            To = request.To.Trim().ToUpperInvariant(),
            Amount = request.Amount,
            ConvertedAmount = result.ConvertedAmount!.Value,
            Base = snapshot.BaseCurrency,
            AsOf = snapshot.Date,
        };

        return Ok(response);
    }

    private IActionResult MapDomainFailure(CurrencyConversionResult result)
    {
        var code = result.ErrorCode ?? ConversionErrorCodes.ConversionFailed;
        return code switch
        {
            ConversionErrorCodes.ExcludedCurrency
            or ConversionErrorCodes.InvalidAmount
            or ConversionErrorCodes.InvalidCurrencyCode
            or ConversionErrorCodes.UnknownCurrency => BadRequest(new { code, message = result.ErrorMessage }),
            _ => BadRequest(new { code, message = result.ErrorMessage }),
        };
    }
}
