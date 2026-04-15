# Currency Converter API

ASP.NET Core 8 solution: domain conversion rules, Frankfurter-backed rates (latest + historical), JWT/RBAC, structured logging (Serilog), OpenTelemetry traces, global rate limiting, and outermost middleware for **correlation IDs** and **unhandled exception → ProblemDetails**.

## How it works

### Solution layout

| Project | Responsibility |
|---------|----------------|
| **CurrencyConverter.Domain** | Pure conversion (`CurrencyConversionService`), ISO-style normalization, excluded currencies, rate sanitization, shared constants (`CurrencyConstants.DefaultBaseCurrency`, `ConversionErrorCodes`). |
| **CurrencyConverter.Integration** | Frankfurter HTTP client, memory cache, historical series + in-memory paging, `ICurrencyProviderFactory` / `RateProviderNames` (`Frankfurter` vs `InMemory`). |
| **CurrencyConverter.Api** | HTTP surface, JWT auth, authorization policies, Serilog + request logging, OpenTelemetry, rate limiter, Swagger, **ExceptionHandlingMiddleware**. |
| **CurrencyConverter.Tests** | xUnit unit tests over the **Domain** project (conversion and exclusions). |

### HTTP request pipeline (order)

1. **ExceptionHandlingMiddleware** (outermost) — assigns a **correlation id** (`X-Correlation-Id` header if absent; otherwise reuses inbound header). Pushes `CorrelationId` into **Serilog** `LogContext` for the whole request. Catches **unhandled** exceptions (when the response has not started) and returns **RFC 7807-style `ProblemDetails`** JSON; adds `extensions.correlationId`. In **Development**, `detail` includes the full exception text; in other environments it is omitted. Maps common exception types to status codes (e.g. `HttpRequestException` → 502, `NotImplementedException` → 501). Client-aborted requests rethrow `OperationCanceledException` without treating it as an app failure.
2. **Swagger** (Development only).
3. **HTTPS redirection**, **Authentication**, **Authorization**.
4. **Serilog request logging** — one line per request (method, path, status, elapsed); enriches with `ClientIp` and `ClientId` from JWT claims (`client_id`, `sub`, or name identifier).
5. **Global rate limiter** — fixed window per authenticated partition key or anonymous IP (see `Program.cs`); `/health` is anonymous and excluded from rate limiting.
6. **Endpoints** — `MapControllers()`; `MapHealthChecks("/health")`.

Controller actions still use **local** `try/catch` where they return specific status codes and bodies; the middleware only handles exceptions that **escape** the pipeline.

### Authentication and authorization

- **JWT Bearer** (HS256). Configuration: `Jwt:Issuer`, `Jwt:Audience`, `Jwt:SigningKey` (≥ 32 UTF-8 bytes).
- Policies (see `AuthPolicies` / `AuthRoles` in the API project):
  - **RatesRead** — roles `RatesReader`, `Converter`, or `Admin`.
  - **Convert** — roles `Converter` or `Admin`.
- Token validation uses short JWT claim names `sub` and `role` (`JwtClaimNames`).

### API surface

| Method | Route | Auth | Behavior |
|--------|-------|------|----------|
| `GET` | `/health` | Anonymous | Liveness; no JWT; rate limiting disabled. |
| `GET` | `/api/v1/rates/latest?base=` | RatesRead | Latest snapshot from **Frankfurter** only. Query `base` defaults to **EUR** (`CurrencyConstants.DefaultBaseCurrency`). Returns `baseCurrency`, `date`, `rates` (excluded currencies stripped). Errors: 400 (validation / invalid operation), 502 (upstream HTTP). |
| `GET` | `/api/v1/rates/history?from=&to=&base=&page=&pageSize=` | RatesRead | Paged historical rates: loads Frankfurter series for `[from, to]`, caches, then pages in memory. Bounds from `Frankfurter:MaxHistorySpanDays` and `MaxPageSize`. Same error pattern as latest. |
| `POST` | `/api/v1/convert` | Convert | Body: `from`, `to`, `amount`. Resolves provider via `RateProvider:Active` (`Frankfurter` or `InMemory`). Fetches **EUR-based** latest snapshot from that provider, then runs **domain** conversion. Response: `ConvertResponse` (trimmed/upper codes, converted amount, snapshot base, `asOf` date). |

### Convert flow (logic)

1. Null body → **400**.
2. Normalize `from` / `to`; excluded list (**TRY, PLN, THB, MXN**) → **400** with `code: EXCLUDED_CURRENCY`; bad codes → **400** with `INVALID_CURRENCY_CODE`.
3. `ICurrencyProviderFactory.Create(null)` uses configured `Active` provider; failure → **500** Problem.
4. `GetLatestRatesAsync(EUR)` on the provider: `NotImplementedException` → **501**; `NotSupportedException` → **400**; `HttpRequestException` → **502** with message payload.
5. `CurrencyConversionService.Convert` on the snapshot: failures map to **400** with domain `code` / `message` (`INVALID_AMOUNT`, `UNKNOWN_CURRENCY`, etc.; see `ConversionErrorCodes`).

Rates are interpreted in the **Frankfurter** shape: values are units of quote currency per **1** unit of base.

### Configuration reference

| Area | Keys / notes |
|------|----------------|
| Frankfurter | `Frankfurter:BaseUrl`, `ApiKey`, `TimeoutSeconds`, cache TTLs, `MaxHistorySpanDays`, `MaxPageSize` |
| Convert provider | `RateProvider:Active` — `Frankfurter` or `InMemory` (HTTP **rates** endpoints always use Frankfurter in code) |
| JWT | `Jwt:Issuer`, `Audience`, `SigningKey` |
| Serilog | `Serilog` section (console sink, levels); uses `FromLogContext` so **CorrelationId** appears when sinks output properties |
| Tracing | `OpenTelemetry:OtlpEndpoint` — empty uses console exporter |

**Production:** set `Jwt:SigningKey` (or environment variables) to a strong secret. Never ship Development-only keys.

## Setup instructions

### Prerequisites

- [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)
- Optional: HTTPS dev cert — `dotnet dev-certs https --trust` (if you use HTTPS URLs)

### Run the API

```bash
cd src/CurrencyConverter.Api
dotnet run
```

- Default HTTP URL (see `Properties/launchSettings.json`): **http://localhost:5296**
- Swagger UI: **http://localhost:5296/swagger** (Development profile)

If the port is in use, stop other `dotnet run` instances or run:

```bash
dotnet run --urls "http://localhost:5288"
```

### JWT for Swagger / clients

Endpoints (except `/health`) require a **Bearer** JWT.

Claims used by the API:

- `role` — RBAC (policies above)
- `sub` / `client_id` — optional; surfaced in request logs as `ClientId`

Sign with **HS256** using the same secret as `Jwt:SigningKey`. Example payload:

```json
{
  "sub": "demo-client",
  "client_id": "demo-client",
  "role": "Admin",
  "iss": "CurrencyConverter",
  "aud": "CurrencyConverter",
  "exp": 2000000000
}
```

In Swagger: **Authorize** → `Bearer <token>`.

Optional: send **`X-Correlation-Id`** on requests to tie logs and responses to your own trace id.

### Build and tests

```bash
cd <repo-root>
dotnet build
dotnet test
```

`CurrencyConverter.Tests` targets the **Domain** assembly only; API and integration paths are not covered by automated tests in this repo yet.

## Assumptions made

- **Frankfurter v1** is the live rate source for **latest** and **history** (`Frankfurter:BaseUrl` defaults to `https://api.frankfurter.dev/v1/`). The original brief referenced `api.frankfurter.app`; v1 on `frankfurter.dev` matches current public docs and response shape.
- **TRY, PLN, THB, MXN** are excluded per brief: rejected on convert inputs and **removed** from rate payloads returned by this API.
- **Convert** uses a **EUR-based** latest snapshot from the selected provider so cross-rates work with the existing domain math; **InMemory** remains **EUR-only** by design.
- **Historical “pagination”** is applied **after** fetching the Frankfurter time series for the requested range (Frankfurter does not paginate server-side). Large ranges are bounded by `MaxHistorySpanDays` / `MaxPageSize`.
- **JWT** uses a **symmetric** signing key for simplicity in a sample/demo; production often uses an external IdP (Entra ID, Auth0, etc.) or asymmetric keys.
- **Rate limiting** is a simple global fixed window per user/IP; not a full abuse-prevention product.
- **No database** is required for the core flow (rates are external; conversion is computed). Persistence was not assumed unless you extend the solution.

## Possible future enhancements

- **Frankfurter v2** migration when you want query params (`quotes`, NDJSON streaming) instead of v1 paths.
- **Distributed cache** (Redis) for rates across scaled instances; today uses in-memory cache per node.
- **Integration tests** with `WebApplicationFactory`, WireMock for Frankfurter, and coverage gates (e.g. 90%+ as in the brief).
- **CI/CD** pipeline (build, test, publish, security scan) and deployment manifests (Docker/Kubernetes).
- **Seq / ELK** Serilog sinks; propagate correlation id on outbound Frankfurter calls (headers) for end-to-end tracing.
- **Additional rate providers** behind the existing factory (ECB-only, commercial feeds) without changing controllers.
- **Audit store** (database) for conversions and admin actions.
- **API versioning** headers/URLs and deprecation policy.
- **Stricter RBAC** (fine-grained policies, scopes) and optional **mTLS** / API keys for service-to-service calls.
