using System.Runtime.Serialization;
using BankConnect.Api.Contracts;

namespace BankConnect.Api.Faults;

[DataContract(Name = "BankFault", Namespace = SoapConstants.Namespaces.Faults)]
public class BankFault
{
    [DataMember(Name = "Code", Order = 1, IsRequired = true)]
    public string Code { get; set; } = string.Empty;

    [DataMember(Name = "Message", Order = 2, IsRequired = true)]
    public string Message { get; set; } = string.Empty;

    [DataMember(Name = "CorrelationId", Order = 3, EmitDefaultValue = false)]
    public string? CorrelationId { get; set; }
}
