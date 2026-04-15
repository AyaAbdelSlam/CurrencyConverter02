using System.Diagnostics;
using System.Net.Mime;
using Microsoft.AspNetCore.Mvc;
using Serilog.Context;

namespace CurrencyConverter.Api.Middleware;

/// <summary>
/// Outermost pipeline hook: assigns a correlation id for Serilog and clients, and turns
/// unhandled exceptions into <see cref="ProblemDetails"/> JSON without leaking details in production.
/// </summary>
public sealed class ExceptionHandlingMiddleware
{
    private readonly RequestDelegate _next;
    private readonly ILogger<ExceptionHandlingMiddleware> _logger;
    private readonly IHostEnvironment _environment;

    public ExceptionHandlingMiddleware(
        RequestDelegate next,
        ILogger<ExceptionHandlingMiddleware> logger,
        IHostEnvironment environment)
    {
        _next = next;
        _logger = logger;
        _environment = environment;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        var correlationId = GetOrCreateCorrelationId(context);
        context.Items[RequestLoggingConstants.CorrelationIdLogProperty] = correlationId;

        context.Response.OnStarting(OnStartingSetCorrelationHeader, (Response: context.Response, CorrelationId: correlationId));

        using (LogContext.PushProperty(RequestLoggingConstants.CorrelationIdLogProperty, correlationId))
        {
            try
            {
                await _next(context).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (context.RequestAborted.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex) when (!context.Response.HasStarted)
            {
                await HandleExceptionAsync(context, ex, correlationId).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                _logger.LogError(
                    ex,
                    "Unhandled exception after response started. CorrelationId: {CorrelationId}",
                    correlationId);
                throw;
            }
        }
    }

    private static Task OnStartingSetCorrelationHeader(object state)
    {
        var s = ((HttpResponse Response, string CorrelationId))state;
        if (!s.Response.HasStarted
            && !s.Response.Headers.ContainsKey(RequestLoggingConstants.CorrelationIdHeader))
            s.Response.Headers.Append(RequestLoggingConstants.CorrelationIdHeader, s.CorrelationId);

        return Task.CompletedTask;
    }

    private static string GetOrCreateCorrelationId(HttpContext context)
    {
        if (context.Request.Headers.TryGetValue(RequestLoggingConstants.CorrelationIdHeader, out var fromHeader))
        {
            var s = fromHeader.ToString();
            if (!string.IsNullOrWhiteSpace(s))
                return s.Trim();
        }

        return Activity.Current?.Id ?? context.TraceIdentifier;
    }

    private async Task HandleExceptionAsync(HttpContext context, Exception exception, string correlationId)
    {
        var (status, title) = MapException(exception);

        _logger.LogError(
            exception,
            "Unhandled exception mapped to {Status}. CorrelationId: {CorrelationId}",
            status,
            correlationId);

        var problem = new ProblemDetails
        {
            Status = status,
            Title = title,
            Detail = _environment.IsDevelopment() ? exception.ToString() : null,
            Instance = context.Request.Path.Value,
        };
        problem.Extensions["correlationId"] = correlationId;

        context.Response.StatusCode = status;
        context.Response.ContentType = MediaTypeNames.Application.Json;

        await context.Response
            .WriteAsJsonAsync(problem, context.RequestAborted)
            .ConfigureAwait(false);
    }

    private static (int Status, string Title) MapException(Exception exception) =>
        exception switch
        {
            ArgumentNullException or ArgumentOutOfRangeException or ArgumentException or FormatException =>
                (StatusCodes.Status400BadRequest, "Bad request"),
            UnauthorizedAccessException => (StatusCodes.Status403Forbidden, "Forbidden"),
            NotImplementedException => (StatusCodes.Status501NotImplemented, "Not implemented"),
            NotSupportedException => (StatusCodes.Status400BadRequest, "Not supported"),
            HttpRequestException => (StatusCodes.Status502BadGateway, "Bad gateway"),
            InvalidOperationException => (StatusCodes.Status400BadRequest, "Invalid operation"),
            _ => (StatusCodes.Status500InternalServerError, "An unexpected error occurred."),
        };
}
