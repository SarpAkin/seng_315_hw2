using System.ServiceModel;
using System.ServiceModel.Channels;
using BankConnect.Api.Middleware;
using SoapCore;
using SoapCore.Extensibility;

namespace BankConnect.Api.Faults;

/// <summary>
/// Transforms domain BankFaultExceptions and unexpected exceptions into standard SOAP 1.1 Faults
/// carrying a typed BankFault payload inside the &lt;detail&gt; element without leaking stack traces.
/// </summary>
public class BankFaultExceptionTransformer : IFaultExceptionTransformer
{
    private readonly ILogger<BankFaultExceptionTransformer> _logger;

    public BankFaultExceptionTransformer(ILogger<BankFaultExceptionTransformer> logger)
    {
        _logger = logger;
    }

    public Message ProvideFault(
        Exception exception,
        MessageVersion messageVersion,
        Message requestMessage,
        ConcurrentXmlNamespaceLookup xmlNamespaceLookup)
    {
        // Unwrap TargetInvocationException if SoapCore invokes service operation via reflection
        var actualException = exception is System.Reflection.TargetInvocationException tie && tie.InnerException != null
            ? tie.InnerException
            : exception;

        var correlationId = CorrelationIdMiddleware.CurrentCorrelationId.Value;

        BankFault faultDetail;
        if (actualException is BankFaultException bankEx)
        {
            _logger.LogWarning(
                "SOAP business fault occurred. Code={FaultCode}, Message={FaultMessage}, CorrelationId={CorrelationId}",
                bankEx.Code,
                bankEx.Message,
                correlationId);

            faultDetail = new BankFault
            {
                Code = bankEx.Code,
                Message = bankEx.Message,
                CorrelationId = correlationId
            };
        }
        else if (actualException is FaultException<BankFault> typedFaultEx)
        {
            faultDetail = typedFaultEx.Detail;
            faultDetail.CorrelationId ??= correlationId;
        }
        else if (actualException is System.Security.Authentication.AuthenticationException)
        {
            _logger.LogWarning(
                "SOAP authentication failure. CorrelationId={CorrelationId}",
                correlationId);

            faultDetail = new BankFault
            {
                Code = BankFaultCodes.Unauthenticated,
                Message = "Authentication is required to access this operation.",
                CorrelationId = correlationId
            };
        }
        else if (actualException is UnauthorizedAccessException)
        {
            _logger.LogWarning(
                "SOAP authorization failure. CorrelationId={CorrelationId}",
                correlationId);

            faultDetail = new BankFault
            {
                Code = BankFaultCodes.Forbidden,
                Message = "You are not allowed to access this resource.",
                CorrelationId = correlationId
            };
        }
        else
        {
            _logger.LogError(
                actualException,
                "Unexpected error while processing SOAP request. CorrelationId={CorrelationId}",
                correlationId);

            faultDetail = new BankFault
            {
                Code = BankFaultCodes.InternalError,
                Message = "An unexpected internal error occurred.",
                CorrelationId = correlationId
            };
        }

        var faultException = new FaultException<BankFault>(
            faultDetail,
            new FaultReason(faultDetail.Message),
            new FaultCode("Client"),
            action: null);

        var defaultTransformer = new DefaultFaultExceptionTransformer<CustomMessage>();
        return defaultTransformer.ProvideFault(faultException, messageVersion, requestMessage, xmlNamespaceLookup);
    }
}
