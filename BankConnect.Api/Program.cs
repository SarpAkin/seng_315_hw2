using System.Text;
using BankConnect.Api.Auth;
using BankConnect.Api.Contracts;
using BankConnect.Api.Faults;
using BankConnect.Api.Middleware;
using BankConnect.Api.Services;
using BankConnect.Api.Stubs;
using BankConnect.Data;
using SoapCore;
using SoapCore.Extensibility;
using BankConnect.Abstractions.Interfaces;
using BankConnect.Api.Messaging;

var builder = WebApplication.CreateBuilder(args);

// 1. Configure CORS for browser-based UI clients calling SOAP endpoints (including SOAPAction preflight headers)
var allowedOrigins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? Array.Empty<string>();
builder.Services.AddCors(options =>
{
    options.AddPolicy("SoapCorsPolicy", policy =>
    {
        if (allowedOrigins.Length > 0)
        {
            policy.WithOrigins(allowedOrigins);
        }
        else
        {
            policy.AllowAnyOrigin();
        }

        policy.WithMethods("GET", "POST", "OPTIONS")
              .WithHeaders("Content-Type", "SOAPAction", "X-Correlation-ID", "Accept", "Authorization")
              .WithExposedHeaders(CorrelationIdMiddleware.HeaderName);
    });
});

// 2. Register SoapCore and custom FaultExceptionTransformer so domain and unexpected errors return SOAP 1.1 BankFaults
builder.Services.AddSoapCore();
builder.Services.AddSingleton<IFaultExceptionTransformer, BankFaultExceptionTransformer>();

// JWT bearer authentication. Must be registered before the SOAP endpoints so UseAuthentication()
// can populate HttpContext.User for the ownership checks in the services.
builder.Services.AddBankConnectJwtAuth(builder.Configuration, builder.Environment);

// Protect every operation except those marked [AllowAnonymous] on the service contracts.
builder.Services.AddSoapMessageProcessor(new AuthorizeOperationMessageProcessor(
    new Dictionary<string, Type>
    {
        [SoapConstants.Endpoints.CustomerService.ToLowerInvariant()] = typeof(ICustomerService),
        [SoapConstants.Endpoints.AccountService.ToLowerInvariant()] = typeof(IAccountService),
        [SoapConstants.Endpoints.TransferService.ToLowerInvariant()] = typeof(ITransferService)
    }));

// 3. Register SOAP Service implementations
builder.Services.AddScoped<ICustomerService, CustomerService>();
builder.Services.AddScoped<IAccountService, AccountService>();
builder.Services.AddScoped<ITransferService, TransferService>();

// 4. Register the data and messaging layers. Both default to stubs when Data:UseInMemoryStubs is
//    enabled; the real Service Bus consumer cannot settle against the in-memory data stubs.
var useDataStubs = builder.Configuration.GetValue<bool>("Data:UseInMemoryStubs");
var useMessagingStubs = builder.Configuration.GetValue<bool?>("Messaging:UseInMemoryStubs") ?? useDataStubs;

if (useDataStubs && !useMessagingStubs)
{
    throw new InvalidOperationException(
        "Data:UseInMemoryStubs=true cannot be combined with Messaging:UseInMemoryStubs=false because the " +
        "Service Bus consumer cannot settle transfers against the in-memory data stubs. Set " +
        "Messaging__UseInMemoryStubs=true, or disable Data:UseInMemoryStubs.");
}

if (useDataStubs)
{
    builder.Services.AddInMemoryStubs();
}
else
{
    builder.Services.AddBankConnectData(builder.Configuration);
}

if (useMessagingStubs)
{
    builder.Services.AddLoggingTransferPublisherStub();
}
else
{
    builder.Services.AddServiceBusTransferMessaging(builder.Configuration);
}


var app = builder.Build();

// 5. Global fallback exception handler middleware (catches any non-SOAP pipeline error and returns generic INTERNAL_ERROR SOAP Fault)
app.Use(async (context, next) =>
{
    try
    {
        await next();
    }
    catch (Exception ex)
    {
        var logger = context.RequestServices.GetRequiredService<ILogger<Program>>();
        var correlationId = CorrelationIdMiddleware.CurrentCorrelationId.Value ?? context.TraceIdentifier;
        logger.LogError(ex, "Unhandled HTTP pipeline exception. CorrelationId={CorrelationId}", correlationId);

        if (!context.Response.HasStarted)
        {
            context.Response.StatusCode = StatusCodes.Status500InternalServerError;
            context.Response.ContentType = "text/xml; charset=utf-8";

            var faultXml = SoapEnvelopeBuilder.BuildFaultEnvelope(new BankFault
            {
                Code = BankFaultCodes.InternalError,
                Message = "An unexpected internal error occurred.",
                CorrelationId = correlationId
            });

            await context.Response.WriteAsync(faultXml, Encoding.UTF8);
        }
    }
});

// 6. Per-request CorrelationId middleware (propagates X-Correlation-ID and attaches logging scope)
app.UseMiddleware<CorrelationIdMiddleware>();

app.UseRouting();
app.UseCors("SoapCorsPolicy");

// Serve the compiled React SPA (wwwroot) and its default document before the SOAP endpoints.
app.UseDefaultFiles();
app.UseStaticFiles();

// Short-circuit CORS preflight OPTIONS requests on SOAP endpoints with 204 No Content
app.Use(async (context, next) =>
{
    if (HttpMethods.IsOptions(context.Request.Method))
    {
        context.Response.StatusCode = StatusCodes.Status204NoContent;
        return;
    }

    await next();
});

// 7. Map SOAP 1.1 Endpoints with DataContractSerializer and ?wsdl generation.
// Authentication runs after the OPTIONS short-circuit (CORS preflight stays unauthenticated) and
// before SoapCore so HttpContext.User is populated and auth failures still become SOAP faults.
app.UseAuthentication();

var appBuilder = (IApplicationBuilder)app;

appBuilder.UseSoapEndpoint<ICustomerService>(
    SoapConstants.Endpoints.CustomerService,
    new SoapEncoderOptions { WriteEncoding = Encoding.UTF8 },
    SoapSerializer.DataContractSerializer);

appBuilder.UseSoapEndpoint<IAccountService>(
    SoapConstants.Endpoints.AccountService,
    new SoapEncoderOptions { WriteEncoding = Encoding.UTF8 },
    SoapSerializer.DataContractSerializer);

appBuilder.UseSoapEndpoint<ITransferService>(
    SoapConstants.Endpoints.TransferService,
    new SoapEncoderOptions { WriteEncoding = Encoding.UTF8 },
    SoapSerializer.DataContractSerializer);

// React Router deep links (for example /transfer) fall back to the SPA shell. SOAP endpoints are
// registered above, so they are matched first.
app.MapFallbackToFile("index.html");

app.Run();

public partial class Program { }
