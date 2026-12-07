namespace BankConnect.Api.Auth;

/// <summary>
/// Configuration for JWT access tokens. Bound from the <c>Auth:Jwt</c> configuration section.
/// </summary>
public sealed class JwtOptions
{
    public const string SectionName = "Auth:Jwt";

    public string Issuer { get; set; } = "BankConnect";

    public string Audience { get; set; } = "BankConnect.Spa";

    public string SigningKey { get; set; } = string.Empty;

    public int AccessTokenMinutes { get; set; } = 480;
}
