using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using BankConnect.Api.Faults;
using Microsoft.AspNetCore.Http;

namespace BankConnect.Api.Auth;

/// <summary>
/// Resolves the authenticated customer from the current HTTP request.
/// </summary>
public interface ICurrentCustomerAccessor
{
    /// <summary>
    /// Returns the customer ID from the token subject.
    /// </summary>
    /// <exception cref="BankFaultException">Thrown when no valid authenticated subject is present.</exception>
    Guid RequireCustomerId();
}

/// <summary>
/// Reads the customer ID from the validated JWT claims. <c>UseAuthentication()</c> must run before
/// the SOAP endpoints so <see cref="HttpContext.User"/> is populated.
/// </summary>
public sealed class CurrentCustomerAccessor : ICurrentCustomerAccessor
{
    private readonly IHttpContextAccessor _httpContextAccessor;

    public CurrentCustomerAccessor(IHttpContextAccessor httpContextAccessor)
    {
        _httpContextAccessor = httpContextAccessor;
    }

    public Guid RequireCustomerId()
    {
        var user = _httpContextAccessor.HttpContext?.User;
        var rawCustomerId =
            user?.FindFirst(JwtRegisteredClaimNames.Sub)?.Value ??
            user?.FindFirst(ClaimTypes.NameIdentifier)?.Value;

        if (Guid.TryParse(rawCustomerId, out var customerId) && customerId != Guid.Empty)
        {
            return customerId;
        }

        throw new BankFaultException(
            BankFaultCodes.Unauthenticated,
            "Authentication is required to access this operation.");
    }
}
