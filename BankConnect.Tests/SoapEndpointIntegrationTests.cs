using System.Net;
using System.Text;
using System.Xml.Linq;
using BankConnect.Abstractions;
using BankConnect.Abstractions.Interfaces;
using BankConnect.Abstractions.Models;
using BankConnect.Api.Contracts;
using BankConnect.Api.Faults;
using BankConnect.Api.Middleware;
using BankConnect.Api.Stubs;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Xunit;

namespace BankConnect.Tests;

public class SoapEndpointIntegrationTests : IClassFixture<BankConnectApiFactory>
{
    private readonly BankConnectApiFactory _factory;

    public SoapEndpointIntegrationTests(BankConnectApiFactory factory)
    {
        _factory = factory;
    }

    [Theory]
    [InlineData(SoapConstants.Endpoints.CustomerService + "?wsdl", SoapConstants.Namespaces.Customer, "CreateCustomer")]
    [InlineData(SoapConstants.Endpoints.AccountService + "?wsdl", SoapConstants.Namespaces.Account, "GetBalance")]
    [InlineData(SoapConstants.Endpoints.TransferService + "?wsdl", SoapConstants.Namespaces.Transfer, "TransferMoney")]
    public async Task WsdlEndpoints_ReturnValidWsdlDocuments(string url, string expectedNamespace, string expectedOperation)
    {
        var client = _factory.CreateClient();
        var response = await client.GetAsync(url);
        var xml = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var doc = XDocument.Parse(xml);
        Assert.NotNull(doc.Root);
        Assert.Contains(expectedNamespace, xml);
        Assert.Contains(expectedOperation, xml);
        Assert.Contains("BankFault", xml);
    }

    [Fact]
    public async Task CustomerService_Wsdl_ContainsLoginOperation()
    {
        var client = _factory.CreateClient();
        var response = await client.GetAsync(SoapConstants.Endpoints.CustomerService + "?wsdl");
        var xml = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("Login", xml);
        Assert.Contains("AccessToken", xml);
        Assert.Contains("TokenType", xml);
        Assert.Contains("ExpiresAtUtc", xml);
        Assert.Contains("Password", xml);
    }

    [Fact]
    public async Task CustomerService_Login_ReturnsCustomerAndTokenForKnownEmail()
    {
        var client = _factory.CreateClient();

        var loginEnvelope = SoapEnvelopeBuilder.BuildRequestEnvelope(
            SoapConstants.Namespaces.Customer,
            "Login",
            new LoginRequest
            {
                Email = "ayse.yilmaz@bankconnect.example",
                Password = DemoCredentials.DemoPassword
            });

        var response = await PostSoapAsync(
            client,
            SoapConstants.Endpoints.CustomerService,
            SoapConstants.Actions.ForCustomer("Login"),
            loginEnvelope);

        var body = await response.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains(InMemoryCustomerRepository.DemoCustomer1Id.ToString("D"), body);
        Assert.Contains("Ayse", body);
        Assert.Contains("AccessToken", body);
        Assert.Contains("Bearer", body);
        Assert.Contains("ExpiresAtUtc", body);
    }

    [Fact]
    public async Task CustomerService_Login_UnknownEmail_ReturnsInvalidCredentialsFault()
    {
        var client = _factory.CreateClient();
        var unknownEmail = $"missing.{Guid.NewGuid():N}@bankconnect.example";

        var loginEnvelope = SoapEnvelopeBuilder.BuildRequestEnvelope(
            SoapConstants.Namespaces.Customer,
            "Login",
            new LoginRequest
            {
                Email = unknownEmail,
                Password = DemoCredentials.DemoPassword
            });

        var response = await PostSoapAsync(
            client,
            SoapConstants.Endpoints.CustomerService,
            SoapConstants.Actions.ForCustomer("Login"),
            loginEnvelope,
            "corr-login-unknown-email");

        var faultXml = await response.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.Contains("<detail>", faultXml);
        Assert.Contains("<Code>INVALID_CREDENTIALS</Code>", faultXml);
        Assert.Contains("<CorrelationId>corr-login-unknown-email</CorrelationId>", faultXml);
    }

    [Fact]
    public async Task CustomerService_Login_WrongPassword_ReturnsInvalidCredentialsFault()
    {
        var client = _factory.CreateClient();

        var loginEnvelope = SoapEnvelopeBuilder.BuildRequestEnvelope(
            SoapConstants.Namespaces.Customer,
            "Login",
            new LoginRequest
            {
                Email = "ayse.yilmaz@bankconnect.example",
                Password = "definitely-wrong-password"
            });

        var response = await PostSoapAsync(
            client,
            SoapConstants.Endpoints.CustomerService,
            SoapConstants.Actions.ForCustomer("Login"),
            loginEnvelope);

        var faultXml = await response.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.Contains("<Code>INVALID_CREDENTIALS</Code>", faultXml);
    }

    [Fact]
    public async Task CustomerService_Login_EmptyPassword_ReturnsValidationError()
    {
        var client = _factory.CreateClient();

        var loginEnvelope = SoapEnvelopeBuilder.BuildRequestEnvelope(
            SoapConstants.Namespaces.Customer,
            "Login",
            new LoginRequest
            {
                Email = "ayse.yilmaz@bankconnect.example",
                Password = string.Empty
            });

        var response = await PostSoapAsync(
            client,
            SoapConstants.Endpoints.CustomerService,
            SoapConstants.Actions.ForCustomer("Login"),
            loginEnvelope);

        var faultXml = await response.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.Contains("<Code>VALIDATION_ERROR</Code>", faultXml);
    }

    [Fact]
    public async Task CustomerService_CreateGetAndUpdateCustomer_WorksOverSoap11()
    {
        var client = _factory.CreateClient();
        var uniqueEmail = $"student.{Guid.NewGuid():N}@bankconnect.example";

        var createEnvelope = SoapEnvelopeBuilder.BuildRequestEnvelope(
            SoapConstants.Namespaces.Customer,
            "CreateCustomer",
            new CreateCustomerRequest
            {
                FirstName = "Zeynep",
                LastName = "Demir",
                Email = uniqueEmail,
                PhoneNumber = "+905559998877",
                Password = DemoCredentials.DemoPassword
            },
            new SoapHeaderData { CorrelationId = "corr-create-customer-1" });

        var createResp = await PostSoapAsync(
            client,
            SoapConstants.Endpoints.CustomerService,
            SoapConstants.Actions.ForCustomer("CreateCustomer"),
            createEnvelope,
            "corr-create-customer-1");

        Assert.Equal(HttpStatusCode.OK, createResp.StatusCode);
        Assert.Equal("corr-create-customer-1", createResp.Headers.GetValues(CorrelationIdMiddleware.HeaderName).First());

        var createBody = await createResp.Content.ReadAsStringAsync();
        Assert.Contains("Zeynep", createBody);
        Assert.Contains(uniqueEmail, createBody);
        Assert.DoesNotContain("Password", createBody);

        // The freshly created customer can authenticate with the password supplied at registration.
        var token = await LoginAndGetTokenAsync(client, uniqueEmail, DemoCredentials.DemoPassword);
        Assert.False(string.IsNullOrWhiteSpace(token));

        var customerId = XDocument.Parse(createBody)
            .Descendants()
            .First(element => element.Name.LocalName == "CustomerId")
            .Value;

        var getEnvelope = SoapEnvelopeBuilder.BuildRequestEnvelope(
            SoapConstants.Namespaces.Customer,
            "GetCustomer",
            new GetCustomerRequest { CustomerId = customerId });

        var getResp = await PostSoapAsync(
            client,
            SoapConstants.Endpoints.CustomerService,
            SoapConstants.Actions.ForCustomer("GetCustomer"),
            getEnvelope,
            accessToken: token);

        Assert.Equal(HttpStatusCode.OK, getResp.StatusCode);
        Assert.Contains(uniqueEmail, await getResp.Content.ReadAsStringAsync());

        var updateEnvelope = SoapEnvelopeBuilder.BuildRequestEnvelope(
            SoapConstants.Namespaces.Customer,
            "UpdateCustomer",
            new UpdateCustomerRequest
            {
                CustomerId = customerId,
                FirstName = "Zeynep",
                LastName = "Demir",
                Email = uniqueEmail,
                PhoneNumber = "+905559998811"
            });

        var updateResp = await PostSoapAsync(
            client,
            SoapConstants.Endpoints.CustomerService,
            SoapConstants.Actions.ForCustomer("UpdateCustomer"),
            updateEnvelope,
            accessToken: token);

        Assert.Equal(HttpStatusCode.OK, updateResp.StatusCode);
        Assert.Contains("+905559998811", await updateResp.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task AccountService_GetBalance_ReturnsBalanceForSeededAccount()
    {
        var client = _factory.CreateClient();

        var getBalanceEnvelope = SoapEnvelopeBuilder.BuildRequestEnvelope(
            SoapConstants.Namespaces.Account,
            "GetBalance",
            new GetBalanceRequest
            {
                Iban = InMemoryAccountRepository.DemoAccount1TryIban
            });

        var token = await LoginAndGetTokenAsync(
            client,
            "ayse.yilmaz@bankconnect.example",
            DemoCredentials.DemoPassword);

        var response = await PostSoapAsync(
            client,
            SoapConstants.Endpoints.AccountService,
            SoapConstants.Actions.ForAccount("GetBalance"),
            getBalanceEnvelope,
            accessToken: token);

        var body = await response.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains(InMemoryAccountRepository.DemoAccount1TryIban, body);
        Assert.Contains("25000", body);
        Assert.Contains("TRY", body);
    }

    [Fact]
    public async Task AccountService_GetBalance_WithoutToken_ReturnsUnauthenticatedFault()
    {
        var client = _factory.CreateClient();

        var getBalanceEnvelope = SoapEnvelopeBuilder.BuildRequestEnvelope(
            SoapConstants.Namespaces.Account,
            "GetBalance",
            new GetBalanceRequest
            {
                Iban = InMemoryAccountRepository.DemoAccount1TryIban
            });

        var response = await PostSoapAsync(
            client,
            SoapConstants.Endpoints.AccountService,
            SoapConstants.Actions.ForAccount("GetBalance"),
            getBalanceEnvelope);

        var faultXml = await response.Content.ReadAsStringAsync();
        // SoapCore maps AuthenticationException to HTTP 401 while still returning the BankFault detail.
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Contains($"<Code>{BankFaultCodes.Unauthenticated}</Code>", faultXml);
    }

    [Fact]
    public async Task AccountService_GetBalance_WithAnotherCustomersToken_ReturnsForbiddenFault()
    {
        var client = _factory.CreateClient();
        var mehmetToken = await LoginAndGetTokenAsync(
            client,
            "mehmet.kaya@bankconnect.example",
            DemoCredentials.DemoPassword);

        var getBalanceEnvelope = SoapEnvelopeBuilder.BuildRequestEnvelope(
            SoapConstants.Namespaces.Account,
            "GetBalance",
            new GetBalanceRequest
            {
                Iban = InMemoryAccountRepository.DemoAccount1TryIban
            });

        var response = await PostSoapAsync(
            client,
            SoapConstants.Endpoints.AccountService,
            SoapConstants.Actions.ForAccount("GetBalance"),
            getBalanceEnvelope,
            accessToken: mehmetToken);

        var faultXml = await response.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.Contains($"<Code>{BankFaultCodes.Forbidden}</Code>", faultXml);
    }

    [Fact]
    public async Task TransferService_InvalidAmount_ReturnsSoap11FaultWithInvalidAmountCodeInDetail()
    {
        var client = _factory.CreateClient();
        var token = await LoginAndGetTokenAsync(
            client,
            "ayse.yilmaz@bankconnect.example",
            DemoCredentials.DemoPassword);

        var invalidTransferEnvelope = SoapEnvelopeBuilder.BuildRequestEnvelope(
            SoapConstants.Namespaces.Transfer,
            "TransferMoney",
            new TransferMoneyRequest
            {
                IdempotencyKey = Guid.NewGuid().ToString("D"),
                FromIban = InMemoryAccountRepository.DemoAccount1TryIban,
                ToIban = InMemoryAccountRepository.DemoAccount2TryIban,
                Amount = -50.00m,
                Currency = "TRY",
                Description = "Invalid negative amount"
            });

        var response = await PostSoapAsync(
            client,
            SoapConstants.Endpoints.TransferService,
            SoapConstants.Actions.ForTransfer("TransferMoney"),
            invalidTransferEnvelope,
            "corr-fault-invalid-amount",
            token);

        var faultXml = await response.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.Contains("<detail>", faultXml);
        Assert.Contains("<Code>INVALID_AMOUNT</Code>", faultXml);
        Assert.Contains("<CorrelationId>corr-fault-invalid-amount</CorrelationId>", faultXml);
    }

    [Fact]
    public async Task GlobalFaultHandler_WhenRepositoryThrowsUnexpectedException_ReturnsInternalErrorFaultWithoutStackTrace()
    {
        using var faultyFactory = _factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<IAccountRepository>();
                services.AddSingleton<IAccountRepository>(new ThrowingAccountRepository());
            });
        });

        var client = faultyFactory.CreateClient();
        var token = await LoginAndGetTokenAsync(
            client,
            "ayse.yilmaz@bankconnect.example",
            DemoCredentials.DemoPassword);

        var getBalanceEnvelope = SoapEnvelopeBuilder.BuildRequestEnvelope(
            SoapConstants.Namespaces.Account,
            "GetBalance",
            new GetBalanceRequest
            {
                Iban = InMemoryAccountRepository.DemoAccount1TryIban
            });

        var response = await PostSoapAsync(
            client,
            SoapConstants.Endpoints.AccountService,
            SoapConstants.Actions.ForAccount("GetBalance"),
            getBalanceEnvelope,
            accessToken: token);

        var faultXml = await response.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.Contains("<detail>", faultXml);
        Assert.Contains($"<Code>{BankFaultCodes.InternalError}</Code>", faultXml);
        Assert.DoesNotContain("SensitiveDatabaseException", faultXml);
        Assert.DoesNotContain("ThrowingAccountRepository", faultXml);
    }

    [Fact]
    public async Task CorsPreflight_AllowsConfiguredOriginAndSoapActionHeader()
    {
        var client = _factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Options, SoapConstants.Endpoints.TransferService);
        request.Headers.Add("Origin", "http://localhost:3000");
        request.Headers.Add("Access-Control-Request-Method", "POST");
        request.Headers.Add("Access-Control-Request-Headers", "content-type,soapaction,x-correlation-id,authorization");

        var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.True(response.Headers.Contains("Access-Control-Allow-Origin"));
        Assert.Equal("http://localhost:3000", response.Headers.GetValues("Access-Control-Allow-Origin").First());
    }

    private static async Task<string> LoginAndGetTokenAsync(
        HttpClient client,
        string email,
        string password)
    {
        var loginEnvelope = SoapEnvelopeBuilder.BuildRequestEnvelope(
            SoapConstants.Namespaces.Customer,
            "Login",
            new LoginRequest
            {
                Email = email,
                Password = password
            });

        var response = await PostSoapAsync(
            client,
            SoapConstants.Endpoints.CustomerService,
            SoapConstants.Actions.ForCustomer("Login"),
            loginEnvelope);

        var body = await response.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var token = XDocument.Parse(body)
            .Descendants()
            .FirstOrDefault(element => element.Name.LocalName == "AccessToken")
            ?.Value;

        Assert.False(string.IsNullOrWhiteSpace(token), $"Login response did not contain an access token: {body}");
        return token!;
    }

    private static async Task<HttpResponseMessage> PostSoapAsync(
        HttpClient client,
        string endpoint,
        string soapAction,
        string soapXml,
        string? correlationId = null,
        string? accessToken = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, endpoint)
        {
            Content = new StringContent(soapXml, Encoding.UTF8, "text/xml")
        };
        request.Headers.Add("SOAPAction", soapAction);
        if (!string.IsNullOrWhiteSpace(correlationId))
        {
            request.Headers.Add(CorrelationIdMiddleware.HeaderName, correlationId);
        }
        if (!string.IsNullOrWhiteSpace(accessToken))
        {
            request.Headers.Add("Authorization", $"Bearer {accessToken}");
        }

        return await client.SendAsync(request);
    }

    private sealed class ThrowingAccountRepository : IAccountRepository
    {
        public Task<AccountDto> CreateAsync(AccountDto account, CancellationToken ct = default) =>
            throw new InvalidOperationException("SensitiveDatabaseException: SQL connection timed out");

        public Task<AccountDto?> GetByIbanAsync(string iban, CancellationToken ct = default) =>
            throw new InvalidOperationException("SensitiveDatabaseException: SQL connection timed out");

        public Task<IReadOnlyList<AccountDto>> GetByCustomerIdAsync(Guid customerId, CancellationToken ct = default) =>
            throw new InvalidOperationException("SensitiveDatabaseException: SQL connection timed out");
    }
}
