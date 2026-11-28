using System.Runtime.Serialization;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using BankConnect.Api.Faults;

namespace BankConnect.Api.Contracts;

/// <summary>
/// Represents an optional SOAP 1.1 Header block (e.g., CorrelationId / ClientId metadata).
/// </summary>
[DataContract(Name = "SoapHeader", Namespace = SoapConstants.Namespaces.Base)]
public class SoapHeaderData
{
    [DataMember(Name = "CorrelationId", Order = 1, EmitDefaultValue = false)]
    public string? CorrelationId { get; set; }
}

/// <summary>
/// Reusable SOAP 1.1 Envelope / Header / Body / Fault XML builder and parser.
/// Eliminates repetitive raw XML strings for <c>&lt;soapenv:Envelope&gt;</c>,
/// <c>&lt;soapenv:Header&gt;</c>, and <c>&lt;soapenv:Body&gt;</c>.
/// </summary>
public static class SoapEnvelopeBuilder
{
    private static readonly XNamespace SoapEnv = SoapConstants.Soap11EnvelopeNamespace;

    /// <summary>
    /// Wraps a typed request contract (serialized via <see cref="DataContractSerializer"/>)
    /// inside a standard SOAP 1.1 <c>Envelope</c>, <c>Header</c>, and <c>Body</c> for the given operation.
    /// </summary>
    /// <typeparam name="TRequest">The request DataContract type (e.g., <see cref="GetBalanceRequest"/>).</typeparam>
    /// <param name="serviceNamespace">Target service XML namespace (e.g., <see cref="SoapConstants.Namespaces.Account"/>).</param>
    /// <param name="operationName">SOAP operation name (e.g., <c>GetBalance</c>).</param>
    /// <param name="request">The request payload object.</param>
    /// <param name="header">Optional SOAP header data.</param>
    /// <param name="parameterName">Operation parameter element name (defaults to <c>request</c>).</param>
    public static string BuildRequestEnvelope<TRequest>(
        string serviceNamespace,
        string operationName,
        TRequest request,
        SoapHeaderData? header = null,
        string parameterName = "request")
    {
        XNamespace svcNs = serviceNamespace;

        var headerElement = new XElement(SoapEnv + "Header");
        if (header is not null && !string.IsNullOrWhiteSpace(header.CorrelationId))
        {
            XNamespace baseNs = SoapConstants.Namespaces.Base;
            headerElement.Add(new XElement(baseNs + "CorrelationId", header.CorrelationId));
        }

        var requestParamElement = SerializeContractToXElement(request, svcNs + parameterName);
        var operationElement = new XElement(svcNs + operationName, requestParamElement);
        var bodyElement = new XElement(SoapEnv + "Body", operationElement);

        var envelope = new XElement(
            SoapEnv + "Envelope",
            new XAttribute(XNamespace.Xmlns + "soapenv", SoapEnv.NamespaceName),
            new XAttribute(XNamespace.Xmlns + "svc", svcNs.NamespaceName),
            headerElement,
            bodyElement);

        return ToXmlString(envelope);
    }

    /// <summary>
    /// Builds a standard SOAP 1.1 Fault <c>Envelope</c> containing a typed <see cref="BankFault"/> inside <c>&lt;detail&gt;</c>.
    /// </summary>
    public static string BuildFaultEnvelope(BankFault fault, string faultCode = "s:Server")
    {
        XNamespace faultNs = SoapConstants.Namespaces.Faults;

        var bankFaultElement = new XElement(
            faultNs + "BankFault",
            new XElement(faultNs + "Code", fault.Code),
            new XElement(faultNs + "Message", fault.Message));

        if (!string.IsNullOrWhiteSpace(fault.CorrelationId))
        {
            bankFaultElement.Add(new XElement(faultNs + "CorrelationId", fault.CorrelationId));
        }

        var envelope = new XElement(
            SoapEnv + "Envelope",
            new XAttribute(XNamespace.Xmlns + "s", SoapEnv.NamespaceName),
            new XElement(
                SoapEnv + "Body",
                new XElement(
                    SoapEnv + "Fault",
                    new XElement("faultcode", faultCode),
                    new XElement("faultstring", fault.Message),
                    new XElement("detail", bankFaultElement))));

        return ToXmlString(envelope);
    }

    private static XElement SerializeContractToXElement<T>(T value, XName rootName)
    {
        var serializer = new DataContractSerializer(
            typeof(T),
            rootName.LocalName,
            rootName.NamespaceName);

        var doc = new XDocument();
        using (var writer = doc.CreateWriter())
        {
            serializer.WriteObject(writer, value);
        }

        return doc.Root!;
    }

    private static string ToXmlString(XElement root)
    {
        var settings = new XmlWriterSettings
        {
            Encoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false),
            Indent = true,
            OmitXmlDeclaration = false
        };

        using var ms = new MemoryStream();
        using (var writer = XmlWriter.Create(ms, settings))
        {
            var doc = new XDocument(new XDeclaration("1.0", "utf-8", null), root);
            doc.Save(writer);
        }

        return Encoding.UTF8.GetString(ms.ToArray());
    }
}

