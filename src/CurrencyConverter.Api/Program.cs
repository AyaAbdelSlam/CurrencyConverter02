using System.Security.Claims;
using System.Text;
using System.Threading.RateLimiting;
using CurrencyConverter.Api.Middleware;
using CurrencyConverter.Domain;
using CurrencyConverter.Integration;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.IdentityModel.Tokens;
using Microsoft.Extensions.Options;
using Microsoft.OpenApi.Models;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;
using Serilog;

var builder = WebApplication.CreateBuilder(args);

Log.Logger = new LoggerConfiguration()
    .ReadFrom.Configuration(builder.Configuration)
    .Enrich.FromLogContext()
    .CreateLogger();

builder.Host.UseSerilog();

builder.Services.AddOpenTelemetry()
    .ConfigureResource(rb => rb.AddService(ApplicationNames.OpenTelemetryServiceName))
    .WithTracing(tb =>
    {
        tb.AddAspNetCoreInstrumentation()
            .AddHttpClientInstrumentation();

        var otlp = builder.Configuration["OpenTelemetry:OtlpEndpoint"];
        if (!string.IsNullOrWhiteSpace(otlp))
        {
            tb.AddOtlpExporter(o => o.Endpoint = new Uri(otlp));
        }
        else
        {
            tb.AddConsoleExporter();
        }
    });

var jwtSection = builder.Configuration.GetSection("Jwt");
var signingKey = jwtSection["SigningKey"]
    ?? throw new InvalidOperationException("Jwt:SigningKey is required.");
var signingBytes = Encoding.UTF8.GetBytes(signingKey);
if (signingBytes.Length < 32)
    throw new InvalidOperationException("Jwt:SigningKey must be at least 32 bytes (UTF-8) for HS256.");

builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidateAudience = true,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            ValidIssuer = jwtSection["Issuer"],
            ValidAudience = jwtSection["Audience"],
            IssuerSigningKey = new SymmetricSecurityKey(signingBytes),
            NameClaimType = JwtClaimNames.Subject,
            RoleClaimType = JwtClaimNames.Role,
        };
    });

builder.Services.AddAuthorization(options =>
{
    options.AddPolicy(
        AuthPolicies.RatesRead,
        p => p.RequireRole(AuthRoles.RatesReader, AuthRoles.Converter, AuthRoles.Admin));
    options.AddPolicy(
        AuthPolicies.Convert,
        p => p.RequireRole(AuthRoles.Converter, AuthRoles.Admin));
});

builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(http =>
    {
        var partitionKey = http.User?.Identity?.IsAuthenticated == true
            ? http.User.FindFirstValue(ClaimTypes.NameIdentifier)
              ?? http.User.FindFirstValue(JwtClaimNames.Subject)
              ?? http.User.FindFirstValue(JwtClaimNames.ClientId)
              ?? RateLimitPartitionKeys.Authenticated
            : http.Connection.RemoteIpAddress?.ToString() ?? RateLimitPartitionKeys.Anonymous;

        return RateLimitPartition.GetFixedWindowLimiter(
            partitionKey,
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 300,
                Window = TimeSpan.FromMinutes(1),
                QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
                QueueLimit = 0,
            });
    });
});

builder.Services.Configure<FrankfurterOptions>(
    builder.Configuration.GetSection(FrankfurterOptions.SectionName));
builder.Services.Configure<RateProviderOptions>(
    builder.Configuration.GetSection(RateProviderOptions.SectionName));

builder.Services.AddMemoryCache();

builder.Services.AddHttpClient(RateProviderNames.Frankfurter, (sp, client) =>
    {
        var opt = sp.GetRequiredService<IOptions<FrankfurterOptions>>().Value;
        var baseUrl = opt.BaseUrl.TrimEnd('/') + "/";
        client.BaseAddress = new Uri(baseUrl);
        client.Timeout = TimeSpan.FromSeconds(Math.Max(10, opt.TimeoutSeconds));
        if (!string.IsNullOrWhiteSpace(opt.ApiKey))
            client.DefaultRequestHeaders.TryAddWithoutValidation("Authorization", $"Bearer {opt.ApiKey}");
    })
    .AddStandardResilienceHandler();

builder.Services.AddSingleton<InMemoryExchangeRateProvider>();
builder.Services.AddSingleton<FrankfurterExchangeRateProvider>();
builder.Services.AddSingleton<IExchangeRateProvider>(sp => sp.GetRequiredService<FrankfurterExchangeRateProvider>());
builder.Services.AddSingleton<IHistoricalExchangeRatesQuery, FrankfurterHistoricalExchangeRatesQuery>();
builder.Services.AddSingleton<ICurrencyProviderFactory, CurrencyProviderFactory>();
builder.Services.AddSingleton<CurrencyConversionService>();

builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddHealthChecks();
builder.Services.AddSwaggerGen(c =>
{
    c.SwaggerDoc("v1", new OpenApiInfo
    {
        Title = "Currency Converter API",
        Version = "v1",
        Description =
            $"JWT: include roles claim ({AuthRoles.RatesReader}, {AuthRoles.Converter}, or {AuthRoles.Admin}). " +
            "Admin can call every endpoint. " +
            $"Optional claim {JwtClaimNames.ClientId} is logged for auditing.",
    });
    c.AddSecurityDefinition(
        SwaggerSecuritySchemeIds.Bearer,
        new OpenApiSecurityScheme
        {
            Description = "JWT Authorization header using Bearer scheme.",
            Name = "Authorization",
            In = ParameterLocation.Header,
            Type = SecuritySchemeType.Http,
            Scheme = "bearer",
            BearerFormat = "JWT",
        });
    c.AddSecurityRequirement(
        new OpenApiSecurityRequirement
        {
            {
                new OpenApiSecurityScheme
                {
                    Reference = new OpenApiReference
                    {
                        Type = ReferenceType.SecurityScheme,
                        Id = SwaggerSecuritySchemeIds.Bearer,
                    },
                },
                Array.Empty<string>()
            },
        });
});

var app = builder.Build();

app.UseMiddleware<ExceptionHandlingMiddleware>();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseHttpsRedirection();

app.UseAuthentication();
app.UseAuthorization();

app.UseSerilogRequestLogging(options =>
{
    options.MessageTemplate =
        "HTTP {RequestMethod} {RequestPath} responded {StatusCode} in {Elapsed:0.0000} ms";
    options.EnrichDiagnosticContext = (diag, http) =>
    {
        diag.Set("ClientIp", http.Connection.RemoteIpAddress?.ToString());
        var clientId = http.User?.FindFirst(JwtClaimNames.ClientId)?.Value
            ?? http.User?.FindFirst(ClaimTypes.NameIdentifier)?.Value
            ?? http.User?.FindFirst(JwtClaimNames.Subject)?.Value
            ?? RateLimitPartitionKeys.Anonymous;
        diag.Set("ClientId", clientId);
    };
});

app.UseRateLimiter();

app.MapHealthChecks("/health").AllowAnonymous().DisableRateLimiting();
app.MapControllers();

try
{
    Log.Information("Starting CurrencyConverter.Api");
    app.Run();
}
finally
{
    Log.CloseAndFlush();
}
