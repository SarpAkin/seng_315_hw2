using System.Runtime.Serialization;
using System.ServiceModel;
using BankConnect.Api.Faults;
using Microsoft.AspNetCore.Authorization;

namespace BankConnect.Api.Contracts;

[ServiceContract(Name = SoapConstants.ServiceNames.Transfer, Namespace = SoapConstants.Namespaces.Transfer)]
public interface ITransferService
{
    [Authorize]
    [OperationContract(Name = "TransferMoney")]
    [FaultContract(typeof(BankFault), Name = "BankFault", Namespace = SoapConstants.Namespaces.Faults)]
    Task<TransferMoneyResponse> TransferMoneyAsync(TransferMoneyRequest request);

    [Authorize]
    [OperationContract(Name = "GetTransferStatus")]
    [FaultContract(typeof(BankFault), Name = "BankFault", Namespace = SoapConstants.Namespaces.Faults)]
    Task<GetTransferStatusResponse> GetTransferStatusAsync(GetTransferStatusRequest request);

    [Authorize]
    [OperationContract(Name = "GetTransactionHistory")]
    [FaultContract(typeof(BankFault), Name = "BankFault", Namespace = SoapConstants.Namespaces.Faults)]
    Task<GetTransactionHistoryResponse> GetTransactionHistoryAsync(GetTransactionHistoryRequest request);
}

[DataContract(Name = "TransferMoneyRequest", Namespace = SoapConstants.Namespaces.Transfer)]
public class TransferMoneyRequest
{
    [DataMember(Name = "IdempotencyKey", Order = 1, IsRequired = true)]
    public string IdempotencyKey { get; set; } = string.Empty;

    [DataMember(Name = "FromIban", Order = 2, IsRequired = true)]
    public string FromIban { get; set; } = string.Empty;

    [DataMember(Name = "ToIban", Order = 3, IsRequired = true)]
    public string ToIban { get; set; } = string.Empty;

    [DataMember(Name = "Amount", Order = 4, IsRequired = true)]
    public decimal Amount { get; set; }

    [DataMember(Name = "Currency", Order = 5, IsRequired = true)]
    public string Currency { get; set; } = string.Empty;

    [DataMember(Name = "Description", Order = 6, IsRequired = false, EmitDefaultValue = false)]
    public string? Description { get; set; }
}

[DataContract(Name = "TransferMoneyResponse", Namespace = SoapConstants.Namespaces.Transfer)]
public class TransferMoneyResponse
{
    [DataMember(Name = "TransactionId", Order = 1, IsRequired = true)]
    public string TransactionId { get; set; } = string.Empty;

    [DataMember(Name = "Status", Order = 2, IsRequired = true)]
    public string Status { get; set; } = "PENDING";

    [DataMember(Name = "CreatedAt", Order = 3, IsRequired = true)]
    public DateTime CreatedAt { get; set; }
}

[DataContract(Name = "GetTransferStatusRequest", Namespace = SoapConstants.Namespaces.Transfer)]
public class GetTransferStatusRequest
{
    [DataMember(Name = "TransactionId", Order = 1, IsRequired = true)]
    public string TransactionId { get; set; } = string.Empty;
}

[DataContract(Name = "GetTransferStatusResponse", Namespace = SoapConstants.Namespaces.Transfer)]
public class GetTransferStatusResponse
{
    [DataMember(Name = "TransactionId", Order = 1, IsRequired = true)]
    public string TransactionId { get; set; } = string.Empty;

    [DataMember(Name = "Status", Order = 2, IsRequired = true)]
    public string Status { get; set; } = string.Empty;

    [DataMember(Name = "FailureReason", Order = 3, IsRequired = false, EmitDefaultValue = false)]
    public string? FailureReason { get; set; }

    [DataMember(Name = "UpdatedAt", Order = 4, IsRequired = true)]
    public DateTime UpdatedAt { get; set; }
}

[DataContract(Name = "GetTransactionHistoryRequest", Namespace = SoapConstants.Namespaces.Transfer)]
public class GetTransactionHistoryRequest
{
    [DataMember(Name = "CustomerId", Order = 1, IsRequired = false, EmitDefaultValue = false)]
    public string? CustomerId { get; set; }

    [DataMember(Name = "Iban", Order = 2, IsRequired = false, EmitDefaultValue = false)]
    public string? Iban { get; set; }

    [DataMember(Name = "FromDate", Order = 3, IsRequired = false, EmitDefaultValue = false)]
    public DateTime? FromDate { get; set; }

    [DataMember(Name = "ToDate", Order = 4, IsRequired = false, EmitDefaultValue = false)]
    public DateTime? ToDate { get; set; }

    [DataMember(Name = "Status", Order = 5, IsRequired = false, EmitDefaultValue = false)]
    public string? Status { get; set; }
}

[DataContract(Name = "GetTransactionHistoryResponse", Namespace = SoapConstants.Namespaces.Transfer)]
public class GetTransactionHistoryResponse
{
    [DataMember(Name = "Transactions", Order = 1, IsRequired = true)]
    public List<TransactionItemContract> Transactions { get; set; } = new();
}

[DataContract(Name = "TransactionItem", Namespace = SoapConstants.Namespaces.Transfer)]
public class TransactionItemContract
{
    [DataMember(Name = "TransactionId", Order = 1, IsRequired = true)]
    public string TransactionId { get; set; } = string.Empty;

    [DataMember(Name = "IdempotencyKey", Order = 2, IsRequired = true)]
    public string IdempotencyKey { get; set; } = string.Empty;

    [DataMember(Name = "FromIban", Order = 3, IsRequired = true)]
    public string FromIban { get; set; } = string.Empty;

    [DataMember(Name = "ToIban", Order = 4, IsRequired = true)]
    public string ToIban { get; set; } = string.Empty;

    [DataMember(Name = "Amount", Order = 5, IsRequired = true)]
    public decimal Amount { get; set; }

    [DataMember(Name = "Currency", Order = 6, IsRequired = true)]
    public string Currency { get; set; } = string.Empty;

    [DataMember(Name = "Description", Order = 7, IsRequired = false, EmitDefaultValue = false)]
    public string? Description { get; set; }

    [DataMember(Name = "Status", Order = 8, IsRequired = true)]
    public string Status { get; set; } = string.Empty;

    [DataMember(Name = "FailureReason", Order = 9, IsRequired = false, EmitDefaultValue = false)]
    public string? FailureReason { get; set; }

    [DataMember(Name = "CreatedAt", Order = 10, IsRequired = true)]
    public DateTime CreatedAt { get; set; }
}
