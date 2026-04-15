namespace CurrencyConverter.Api;

/// <summary>JWT / OIDC claim types used beyond standard <see cref="System.Security.Claims.ClaimTypes"/>.</summary>
public static class JwtClaimNames
{
    public const string Subject = "sub";
    public const string Role = "role";
    public const string ClientId = "client_id";
}
