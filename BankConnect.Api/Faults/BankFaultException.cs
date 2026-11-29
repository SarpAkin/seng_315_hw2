namespace BankConnect.Api.Faults;

public class BankFaultException : Exception
{
    public string Code { get; }

    public BankFaultException(string code, string message)
        : base(message)
    {
        Code = code;
    }
}

