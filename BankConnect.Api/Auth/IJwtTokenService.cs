using BankConnect.Abstractions.Models;

namespace BankConnect.Api.Auth;

/// <summary>
/// A freshly issued access token and the metadata clients need to store it.
/// </summary>
public sealed record JwtTokenResult(string AccessToken, string TokenType, DateTime ExpiresAtUtc);

/// <summary>
/// Issues signed JWT access tokens for authenticated customers.
/// </summary>
public interface IJwtTokenService
{
    JwtTokenResult CreateToken(CustomerDto customer);
}
