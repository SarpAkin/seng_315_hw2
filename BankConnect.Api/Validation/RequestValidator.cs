using System.Text.RegularExpressions;
using BankConnect.Api.Faults;

namespace BankConnect.Api.Validation;

/// <summary>
/// Centralized validation rules for SOAP API request payloads.
/// Throws <see cref="BankFaultException"/> with standard <see cref="BankFaultCodes"/> when validation fails.
/// </summary>
public static partial class RequestValidator
{
    private static readonly HashSet<string> SupportedCurrencies = new(StringComparer.OrdinalIgnoreCase)
    {
        "TRY", "USD", "EUR"
    };

    private static readonly HashSet<string> SupportedTransactionStatuses = new(StringComparer.OrdinalIgnoreCase)
    {
        "PENDING", "COMPLETED", "FAILED"
    };

    // IBAN format: 2 letters country code + 2 check digits + 11 to 30 alphanumeric characters (total 15..34 chars)
    [GeneratedRegex(@"^[A-Z]{2}[0-9]{2}[A-Z0-9]{11,30}$", RegexOptions.Compiled)]
    private static partial Regex IbanRegex();

    [GeneratedRegex(@"^[^@\s]+@[^@\s]+\.[^@\s]+$", RegexOptions.Compiled)]
    private static partial Regex EmailRegex();

    public static void EnsureNotNull<T>(T? request, string requestName = "Request") where T : class
    {
        if (request is null)
        {
            throw new BankFaultException(BankFaultCodes.ValidationError, $"{requestName} payload is required.");
        }
    }

    public static string ValidateRequiredString(string? value, string fieldName)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new BankFaultException(BankFaultCodes.ValidationError, $"{fieldName} is required.");
        }

        return value.Trim();
    }

    public static Guid ValidateRequiredGuid(string? value, string fieldName)
    {
        if (string.IsNullOrWhiteSpace(value) ||
            !Guid.TryParse(value.Trim(), out var parsedGuid) ||
            parsedGuid == Guid.Empty)
        {
            throw new BankFaultException(
                BankFaultCodes.ValidationError,
                $"{fieldName} must be a valid non-empty GUID.");
        }

        return parsedGuid;
    }

    public static string ValidateEmail(string? email)
    {
        var trimmed = ValidateRequiredString(email, "Email");
        if (!EmailRegex().IsMatch(trimmed))
        {
            throw new BankFaultException(BankFaultCodes.ValidationError, "Email format is invalid.");
        }

        return trimmed;
    }

    public static string ValidateIban(string? iban, string fieldName = "Iban")
    {
        if (string.IsNullOrWhiteSpace(iban))
        {
            throw new BankFaultException(BankFaultCodes.ValidationError, $"{fieldName} is required.");
        }

        // Normalize by removing spaces and uppercasing
        var normalized = iban.Replace(" ", string.Empty).Trim().ToUpperInvariant();
        if (normalized.Length < 15 || normalized.Length > 34 || !IbanRegex().IsMatch(normalized))
        {
            throw new BankFaultException(
                BankFaultCodes.ValidationError,
                $"{fieldName} format is invalid. Expected 15-34 alphanumeric characters starting with a 2-letter country code and 2 check digits.");
        }

        return normalized;
    }

    public static string ValidateCurrency(string? currency)
    {
        var trimmed = ValidateRequiredString(currency, "Currency").ToUpperInvariant();
        if (!SupportedCurrencies.Contains(trimmed))
        {
            throw new BankFaultException(
                BankFaultCodes.ValidationError,
                $"Currency '{currency}' is not supported. Supported currencies are: TRY, USD, EUR.");
        }

        return trimmed;
    }

    public static void ValidatePositiveAmount(decimal amount)
    {
        if (amount <= 0)
        {
            throw new BankFaultException(
                BankFaultCodes.InvalidAmount,
                "Transfer amount must be greater than zero.");
        }
    }

    public static void ValidateInitialDeposit(decimal initialDeposit)
    {
        if (initialDeposit < 0)
        {
            throw new BankFaultException(
                BankFaultCodes.InvalidAmount,
                "Initial deposit cannot be negative.");
        }
    }

    public static void ValidateDistinctIbans(string fromIban, string toIban)
    {
        if (string.Equals(fromIban, toIban, StringComparison.OrdinalIgnoreCase))
        {
            throw new BankFaultException(
                BankFaultCodes.ValidationError,
                "Source IBAN (FromIban) and destination IBAN (ToIban) cannot be the same.");
        }
    }

    public static string? ValidateOptionalStatus(string? status)
    {
        if (string.IsNullOrWhiteSpace(status))
        {
            return null;
        }

        var normalized = status.Trim().ToUpperInvariant();
        if (!SupportedTransactionStatuses.Contains(normalized))
        {
            throw new BankFaultException(
                BankFaultCodes.ValidationError,
                $"Transaction status '{status}' is invalid. Allowed values: PENDING, COMPLETED, FAILED.");
        }

        return normalized;
    }

    public static string ValidateNewPassword(string? password)
    {
        if (string.IsNullOrWhiteSpace(password))
        {
            throw new BankFaultException(BankFaultCodes.ValidationError, "Password is required.");
        }

        // Passwords are intentionally not trimmed: leading/trailing spaces are part of the secret.
        if (password.Length < 8)
        {
            throw new BankFaultException(
                BankFaultCodes.ValidationError,
                "Password must be at least 8 characters long.");
        }

        if (password.Length > 128)
        {
            throw new BankFaultException(
                BankFaultCodes.ValidationError,
                "Password must be at most 128 characters long.");
        }

        return password;
    }

    public static string ValidateLoginPassword(string? password)
    {
        if (string.IsNullOrEmpty(password))
        {
            throw new BankFaultException(BankFaultCodes.ValidationError, "Password is required.");
        }

        // No minimum length on login so existing credentials keep working; only bound the input.
        if (password.Length > 128)
        {
            throw new BankFaultException(
                BankFaultCodes.ValidationError,
                "Password must be at most 128 characters long.");
        }

        return password;
    }
}

