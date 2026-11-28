using System.Runtime.Serialization;
using System.ServiceModel;
using BankConnect.Api.Faults;

namespace BankConnect.Api.Contracts;

[ServiceContract(Name = SoapConstants.ServiceNames.Customer, Namespace = SoapConstants.Namespaces.Customer)]
public interface ICustomerService
{
    [OperationContract(Name = "CreateCustomer")]
    [FaultContract(typeof(BankFault), Name = "BankFault", Namespace = SoapConstants.Namespaces.Faults)]
    Task<CreateCustomerResponse> CreateCustomerAsync(CreateCustomerRequest request);

    [OperationContract(Name = "GetCustomer")]
    [FaultContract(typeof(BankFault), Name = "BankFault", Namespace = SoapConstants.Namespaces.Faults)]
    Task<GetCustomerResponse> GetCustomerAsync(GetCustomerRequest request);

    [OperationContract(Name = "UpdateCustomer")]
    [FaultContract(typeof(BankFault), Name = "BankFault", Namespace = SoapConstants.Namespaces.Faults)]
    Task<UpdateCustomerResponse> UpdateCustomerAsync(UpdateCustomerRequest request);
}

[DataContract(Name = "CreateCustomerRequest", Namespace = SoapConstants.Namespaces.Customer)]
public class CreateCustomerRequest
{
    [DataMember(Name = "FirstName", Order = 1, IsRequired = true)]
    public string FirstName { get; set; } = string.Empty;

    [DataMember(Name = "LastName", Order = 2, IsRequired = true)]
    public string LastName { get; set; } = string.Empty;

    [DataMember(Name = "Email", Order = 3, IsRequired = true)]
    public string Email { get; set; } = string.Empty;

    [DataMember(Name = "PhoneNumber", Order = 4, IsRequired = true)]
    public string PhoneNumber { get; set; } = string.Empty;
}

[DataContract(Name = "CreateCustomerResponse", Namespace = SoapConstants.Namespaces.Customer)]
public class CreateCustomerResponse
{
    [DataMember(Name = "Customer", Order = 1, IsRequired = true)]
    public CustomerContract Customer { get; set; } = new();
}

[DataContract(Name = "GetCustomerRequest", Namespace = SoapConstants.Namespaces.Customer)]
public class GetCustomerRequest
{
    [DataMember(Name = "CustomerId", Order = 1, IsRequired = true)]
    public string CustomerId { get; set; } = string.Empty;
}

[DataContract(Name = "GetCustomerResponse", Namespace = SoapConstants.Namespaces.Customer)]
public class GetCustomerResponse
{
    [DataMember(Name = "Customer", Order = 1, IsRequired = true)]
    public CustomerContract Customer { get; set; } = new();
}

[DataContract(Name = "UpdateCustomerRequest", Namespace = SoapConstants.Namespaces.Customer)]
public class UpdateCustomerRequest
{
    [DataMember(Name = "CustomerId", Order = 1, IsRequired = true)]
    public string CustomerId { get; set; } = string.Empty;

    [DataMember(Name = "FirstName", Order = 2, IsRequired = true)]
    public string FirstName { get; set; } = string.Empty;

    [DataMember(Name = "LastName", Order = 3, IsRequired = true)]
    public string LastName { get; set; } = string.Empty;

    [DataMember(Name = "Email", Order = 4, IsRequired = true)]
    public string Email { get; set; } = string.Empty;

    [DataMember(Name = "PhoneNumber", Order = 5, IsRequired = true)]
    public string PhoneNumber { get; set; } = string.Empty;
}

[DataContract(Name = "UpdateCustomerResponse", Namespace = SoapConstants.Namespaces.Customer)]
public class UpdateCustomerResponse
{
    [DataMember(Name = "Customer", Order = 1, IsRequired = true)]
    public CustomerContract Customer { get; set; } = new();
}

[DataContract(Name = "Customer", Namespace = SoapConstants.Namespaces.Customer)]
public class CustomerContract
{
    [DataMember(Name = "CustomerId", Order = 1, IsRequired = true)]
    public string CustomerId { get; set; } = string.Empty;

    [DataMember(Name = "FirstName", Order = 2, IsRequired = true)]
    public string FirstName { get; set; } = string.Empty;

    [DataMember(Name = "LastName", Order = 3, IsRequired = true)]
    public string LastName { get; set; } = string.Empty;

    [DataMember(Name = "Email", Order = 4, IsRequired = true)]
    public string Email { get; set; } = string.Empty;

    [DataMember(Name = "PhoneNumber", Order = 5, IsRequired = true)]
    public string PhoneNumber { get; set; } = string.Empty;

    [DataMember(Name = "CreatedAt", Order = 6, IsRequired = true)]
    public DateTime CreatedAt { get; set; }

    [DataMember(Name = "UpdatedAt", Order = 7, IsRequired = true)]
    public DateTime UpdatedAt { get; set; }
}
