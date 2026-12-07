using System.Runtime.Serialization;
using System.ServiceModel;
using BankConnect.Api.Faults;
using Microsoft.AspNetCore.Authorization;

namespace BankConnect.Api.Contracts;

[ServiceContract(Name = SoapConstants.ServiceNames.Account, Namespace = SoapConstants.Namespaces.Account)]
public interface IAccountService
{
    [Authorize]
    [OperationContract(Name = "OpenAccount")]
    [FaultContract(typeof(BankFault), Name = "BankFault", Namespace = SoapConstants.Namespaces.Faults)]
    Task<OpenAccountResponse> OpenAccountAsync(OpenAccountRequest request);

    [Authorize]
    [OperationContract(Name = "GetBalance")]
    [FaultContract(typeof(BankFault), Name = "BankFault", Namespace = SoapConstants.Namespaces.Faults)]
    Task<GetBalanceResponse> GetBalanceAsync(GetBalanceRequest request);

    [Authorize]
    [OperationContract(Name = "GetAccountsByCustomer")]
    [FaultContract(typeof(BankFault), Name = "BankFault", Namespace = SoapConstants.Namespaces.Faults)]
    Task<GetAccountsByCustomerResponse> GetAccountsByCustomerAsync(GetAccountsByCustomerRequest request);
}

[DataContract(Name = "OpenAccountRequest", Namespace = SoapConstants.Namespaces.Account)]
public class OpenAccountRequest
{
    [DataMember(Name = "CustomerId", Order = 1, IsRequired = true)]
    public string CustomerId { get; set; } = string.Empty;

    [DataMember(Name = "Currency", Order = 2, IsRequired = true)]
    public string Currency { get; set; } = string.Empty;

    [DataMember(Name = "InitialDeposit", Order = 3, IsRequired = false)]
    public decimal InitialDeposit { get; set; }
}

[DataContract(Name = "OpenAccountResponse", Namespace = SoapConstants.Namespaces.Account)]
public class OpenAccountResponse
{
    [DataMember(Name = "Account", Order = 1, IsRequired = true)]
    public AccountContract Account { get; set; } = new();
}

[DataContract(Name = "GetBalanceRequest", Namespace = SoapConstants.Namespaces.Account)]
public class GetBalanceRequest
{
    [DataMember(Name = "Iban", Order = 1, IsRequired = true)]
    public string Iban { get; set; } = string.Empty;
}

[DataContract(Name = "GetBalanceResponse", Namespace = SoapConstants.Namespaces.Account)]
public class GetBalanceResponse
{
    [DataMember(Name = "Iban", Order = 1, IsRequired = true)]
    public string Iban { get; set; } = string.Empty;

    [DataMember(Name = "Balance", Order = 2, IsRequired = true)]
    public decimal Balance { get; set; }

    [DataMember(Name = "Currency", Order = 3, IsRequired = true)]
    public string Currency { get; set; } = string.Empty;

    [DataMember(Name = "Status", Order = 4, IsRequired = true)]
    public string Status { get; set; } = "ACTIVE";

    [DataMember(Name = "UpdatedAt", Order = 5, IsRequired = true)]
    public DateTime UpdatedAt { get; set; }
}

[DataContract(Name = "GetAccountsByCustomerRequest", Namespace = SoapConstants.Namespaces.Account)]
public class GetAccountsByCustomerRequest
{
    [DataMember(Name = "CustomerId", Order = 1, IsRequired = true)]
    public string CustomerId { get; set; } = string.Empty;
}

[DataContract(Name = "GetAccountsByCustomerResponse", Namespace = SoapConstants.Namespaces.Account)]
public class GetAccountsByCustomerResponse
{
    [DataMember(Name = "CustomerId", Order = 1, IsRequired = true)]
    public string CustomerId { get; set; } = string.Empty;

    [DataMember(Name = "Accounts", Order = 2, IsRequired = true)]
    public List<AccountContract> Accounts { get; set; } = new();
}

[DataContract(Name = "Account", Namespace = SoapConstants.Namespaces.Account)]
public class AccountContract
{
    [DataMember(Name = "AccountId", Order = 1, IsRequired = true)]
    public string AccountId { get; set; } = string.Empty;

    [DataMember(Name = "CustomerId", Order = 2, IsRequired = true)]
    public string CustomerId { get; set; } = string.Empty;

    [DataMember(Name = "Iban", Order = 3, IsRequired = true)]
    public string Iban { get; set; } = string.Empty;

    [DataMember(Name = "Currency", Order = 4, IsRequired = true)]
    public string Currency { get; set; } = string.Empty;

    [DataMember(Name = "Balance", Order = 5, IsRequired = true)]
    public decimal Balance { get; set; }

    [DataMember(Name = "Status", Order = 6, IsRequired = true)]
    public string Status { get; set; } = "ACTIVE";

    [DataMember(Name = "CreatedAt", Order = 7, IsRequired = true)]
    public DateTime CreatedAt { get; set; }
}
