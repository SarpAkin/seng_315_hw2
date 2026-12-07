using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using BankConnect.Abstractions.Models;
using Microsoft.IdentityModel.Tokens;

namespace BankConnect.Api.Auth;

/// <summary>
/// Issues stateless HS256 JWT access tokens. The customer ID is carried in the <c>sub</c> claim;
/// inbound claim mapping is disabled in the bearer registration so it stays <c>sub</c>.
/// </summary>
public sealed class JwtTokenService : IJwtTokenService
{
    private readonly JwtOptions _options;
    private readonly JwtSecurityTokenHandler _handler = new();

    public JwtTokenService(JwtOptions options)
    {
        _options = options;
    }

    public JwtTokenResult CreateToken(CustomerDto customer)
    {
        var issuedAt = DateTime.UtcNow;
        var expiresAt = issuedAt.AddMinutes(_options.AccessTokenMinutes);

        var claims = new[]
        {
            new Claim(JwtRegisteredClaimNames.Sub, customer.CustomerId.ToString("D")),
            new Claim(JwtRegisteredClaimNames.Email, customer.Email),
            new Claim(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString("D")),
            new Claim(
                JwtRegisteredClaimNames.Iat,
                EpochTime.GetIntDate(issuedAt).ToString(),
                ClaimValueTypes.Integer64)
        };

        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(_options.SigningKey));
        var credentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);
        var token = new JwtSecurityToken(
            issuer: _options.Issuer,
            audience: _options.Audience,
            claims: claims,
            notBefore: issuedAt,
            expires: expiresAt,
            signingCredentials: credentials);

        return new JwtTokenResult(_handler.WriteToken(token), "Bearer", expiresAt);
    }
}
