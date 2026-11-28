using BankConnect.Api.Faults;
using BankConnect.Api.Validation;
using Xunit;

namespace BankConnect.Tests;

public class ValidationTests
{
    [Theory]
    [InlineData(0)]
    [InlineData(-0.01)]
    [InlineData(-500)]
    public void ValidatePositiveAmount_WhenZeroOrNegative_ThrowsInvalidAmountFault(decimal amount)
    {
        var ex = Assert.Throws<BankFaultException>(() => RequestValidator.ValidatePositiveAmount(amount));
        Assert.Equal(BankFaultCodes.InvalidAmount, ex.Code);
    }

    [Fact]
    public void ValidatePositiveAmount_WhenPositive_Succeeds()
    {
        var ex = Record.Exception(() => RequestValidator.ValidatePositiveAmount(100.50m));
        Assert.Null(ex);
    }

    [Theory]
    [InlineData("TRY", "TRY")]
    [InlineData("usd", "USD")]
    [InlineData("Eur ", "EUR")]
    public void ValidateCurrency_SupportedCurrencies_ReturnsNormalizedCode(string input, string expected)
    {
        var result = RequestValidator.ValidateCurrency(input);
        Assert.Equal(expected, result);
    }

    [Theory]
    [InlineData("")]
    [InlineData("GBP")]
    [InlineData("JPY")]
    public void ValidateCurrency_UnsupportedOrEmpty_ThrowsValidationError(string currency)
    {
        var ex = Assert.Throws<BankFaultException>(() => RequestValidator.ValidateCurrency(currency));
        Assert.Equal(BankFaultCodes.ValidationError, ex.Code);
    }

    [Theory]
    [InlineData("TR330006100519786457841326")]
    [InlineData("tr33 0006 1005 1978 6457 8413 26")]
    [InlineData("DE89370400440532013000")]
    public void ValidateIban_ValidFormats_ReturnsNormalizedIban(string iban)
    {
        var normalized = RequestValidator.ValidateIban(iban);
        Assert.DoesNotContain(" ", normalized);
        Assert.Equal(normalized.ToUpperInvariant(), normalized);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("TR12345")] // too short (<15)
    [InlineData("12345678901234567890")] // does not start with 2 letters
    [InlineData("TR330006100519786457841326000000000000")] // too long (>34)
    public void ValidateIban_InvalidFormats_ThrowsValidationError(string invalidIban)
    {
        var ex = Assert.Throws<BankFaultException>(() => RequestValidator.ValidateIban(invalidIban));
        Assert.Equal(BankFaultCodes.ValidationError, ex.Code);
    }

    [Fact]
    public void ValidateDistinctIbans_SameFromAndToIban_ThrowsValidationError()
    {
        var iban = "TR330006100519786457841326";
        var ex = Assert.Throws<BankFaultException>(() => RequestValidator.ValidateDistinctIbans(iban, iban));
        Assert.Equal(BankFaultCodes.ValidationError, ex.Code);
    }

    [Theory]
    [InlineData("")]
    [InlineData("not-a-guid")]
    [InlineData("00000000-0000-0000-0000-000000000000")]
    public void ValidateRequiredGuid_EmptyOrInvalid_ThrowsValidationError(string value)
    {
        var ex = Assert.Throws<BankFaultException>(() => RequestValidator.ValidateRequiredGuid(value, "IdempotencyKey"));
        Assert.Equal(BankFaultCodes.ValidationError, ex.Code);
    }

    [Theory]
    [InlineData("")]
    [InlineData("invalid-email")]
    [InlineData("user@")]
    [InlineData("@example.com")]
    public void ValidateEmail_InvalidEmail_ThrowsValidationError(string email)
    {
        var ex = Assert.Throws<BankFaultException>(() => RequestValidator.ValidateEmail(email));
        Assert.Equal(BankFaultCodes.ValidationError, ex.Code);
    }

    [Fact]
    public void ValidateEmail_ValidEmail_ReturnsTrimmedEmail()
    {
        var email = RequestValidator.ValidateEmail("  customer@bankconnect.example ");
        Assert.Equal("customer@bankconnect.example", email);
    }
}

