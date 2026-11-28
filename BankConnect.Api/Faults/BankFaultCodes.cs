namespace BankConnect.Api.Faults;

public static class BankFaultCodes
{
    public const string InvalidAmount = "INVALID_AMOUNT";
    public const string AccountNotFound = "ACCOUNT_NOT_FOUND";
    public const string CustomerNotFound = "CUSTOMER_NOT_FOUND";
    public const string DuplicateRequest = "DUPLICATE_REQUEST";
    public const string ValidationError = "VALIDATION_ERROR";
    public const string InternalError = "INTERNAL_ERROR";
}

