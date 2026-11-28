namespace BankConnect.Api.Contracts;

/// <summary>
/// Centralized SOAP 1.1 namespaces, endpoints, and SOAPAction URI builders
/// used across contracts, middleware, and test clients to eliminate string repetition.
/// </summary>
public static class SoapConstants
{
    public const string Soap11EnvelopeNamespace = "http://schemas.xmlsoap.org/soap/envelope/";
    public const string XmlSchemaInstanceNamespace = "http://www.w3.org/2001/XMLSchema-instance";
    public const string XmlSchemaNamespace = "http://www.w3.org/2001/XMLSchema";

    public static class Namespaces
    {
        public const string Base = "http://bankconnect.example";
        public const string Customer = Base + "/customer";
        public const string Account = Base + "/account";
        public const string Transfer = Base + "/transfer";
        public const string Faults = Base + "/faults";
    }

    public static class Endpoints
    {
        public const string CustomerService = "/CustomerService.svc";
        public const string AccountService = "/AccountService.svc";
        public const string TransferService = "/TransferService.svc";
    }

    public static class ServiceNames
    {
        public const string Customer = "CustomerService";
        public const string Account = "AccountService";
        public const string Transfer = "TransferService";
    }

    public static class Actions
    {
        public static string ForCustomer(string operationName) =>
            $"{Namespaces.Customer}/{ServiceNames.Customer}/{operationName}";

        public static string ForAccount(string operationName) =>
            $"{Namespaces.Account}/{ServiceNames.Account}/{operationName}";

        public static string ForTransfer(string operationName) =>
            $"{Namespaces.Transfer}/{ServiceNames.Transfer}/{operationName}";
    }
}

