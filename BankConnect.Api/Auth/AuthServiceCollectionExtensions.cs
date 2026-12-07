using System.IdentityModel.Tokens.Jwt;
using System.Security.Cryptography;
using System.Text;
using BankConnect.Abstractions.Models;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.IdentityModel.Tokens;

namespace BankConnect.Api.Auth;

/// <summary>
/// Registers JWT bearer authentication, token issuance, and the current-customer accessor.
/// </summary>
public static class AuthServiceCollectionExtensions
{
    private const string PlaceholderPrefix = "PLACEHOLDER_";
    private const int MinimumSigningKeyBytes = 32;

    public static IServiceCollection AddBankConnectJwtAuth(
        this IServiceCollection services,
        IConfiguration configuration,
        IHostEnvironment environment)
    {
        var options = configuration.GetSection(JwtOptions.SectionName).Get<JwtOptions>() ?? new JwtOptions();

        options.Issuer = string.IsNullOrWhiteSpace(options.Issuer) ? "BankConnect" : options.Issuer;
        options.Audience = string.IsNullOrWhiteSpace(options.Audience) ? "BankConnect.Spa" : options.Audience;
        options.AccessTokenMinutes = options.AccessTokenMinutes > 0 ? options.AccessTokenMinutes : 480;
        options.SigningKey = ResolveSigningKey(options.SigningKey, environment);

        services.AddSingleton(options);
        services.AddHttpContextAccessor();
        services.AddSingleton<IJwtTokenService, JwtTokenService>();
        services.AddScoped<ICurrentCustomerAccessor, CurrentCustomerAccessor>();
        services.AddSingleton<IPasswordHasher<CustomerCredentialDto>, PasswordHasher<CustomerCredentialDto>>();

        services
            .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
            .AddJwtBearer(bearer =>
            {
                // Keep the short JWT claim names ("sub", "email") instead of the long .NET URIs.
                bearer.MapInboundClaims = false;

                bearer.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidateIssuer = true,
                    ValidIssuer = options.Issuer,
                    ValidateAudience = true,
                    ValidAudience = options.Audience,
                    ValidateIssuerSigningKey = true,
                    IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(options.SigningKey)),
                    ValidateLifetime = true,
                    ClockSkew = TimeSpan.FromSeconds(30),
                    NameClaimType = JwtRegisteredClaimNames.Sub
                };
            });

        return services;
    }

    private static string ResolveSigningKey(string? configuredKey, IHostEnvironment environment)
    {
        if (IsUsableSigningKey(configuredKey))
        {
            return configuredKey!;
        }

        if (!environment.IsDevelopment())
        {
            throw new InvalidOperationException(
                "Auth:Jwt:SigningKey must be configured with at least 32 UTF-8 bytes (for example a " +
                "Base64 value from `openssl rand -base64 48`). Supply it through Auth__Jwt__SigningKey. " +
                "In Development an ephemeral key is generated automatically, but tokens then stop " +
                "working after each API restart.");
        }

        var ephemeralKey = Convert.ToBase64String(RandomNumberGenerator.GetBytes(48));
        Console.Error.WriteLine(
            "[BankConnect] WARNING: Auth:Jwt:SigningKey is missing or a placeholder. " +
            "Using an ephemeral development signing key; issued tokens become invalid when the API restarts.");

        return ephemeralKey;
    }

    private static bool IsUsableSigningKey(string? key)
    {
        return !string.IsNullOrWhiteSpace(key)
            && !key.StartsWith(PlaceholderPrefix, StringComparison.OrdinalIgnoreCase)
            && Encoding.UTF8.GetByteCount(key) >= MinimumSigningKeyBytes;
    }
}
