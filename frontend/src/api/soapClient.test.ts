import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { getAccountsByCustomer } from './accountService'
import { NAMESPACES, ACCESS_TOKEN_STORAGE_KEY } from './config'
import { login } from './customerService'
import { SoapFaultError } from './errors'
import { buildEnvelope } from './soapClient'
import {
  getTransactionHistory,
  getTransferStatus,
  transferMoney,
} from './transferService'

const loginResponse = `<?xml version="1.0" encoding="utf-8"?>
<s:Envelope xmlns:s="http://schemas.xmlsoap.org/soap/envelope/">
  <s:Body>
    <LoginResponse xmlns="http://bankconnect.example/customer">
      <LoginResult xmlns:i="http://www.w3.org/2001/XMLSchema-instance">
        <Customer>
          <CustomerId>11111111-1111-1111-1111-111111111111</CustomerId>
          <FirstName>Ayse</FirstName>
          <LastName>Yilmaz</LastName>
          <Email>ayse.yilmaz@bankconnect.example</Email>
          <PhoneNumber>+905551112233</PhoneNumber>
          <CreatedAt>2026-01-15T09:00:00Z</CreatedAt>
          <UpdatedAt>2026-01-15T09:00:00Z</UpdatedAt>
        </Customer>
        <AccessToken>test-access-token</AccessToken>
        <TokenType>Bearer</TokenType>
        <ExpiresAtUtc>2026-01-15T17:00:00Z</ExpiresAtUtc>
      </LoginResult>
    </LoginResponse>
  </s:Body>
</s:Envelope>`

const accountsResponse = `<?xml version="1.0" encoding="utf-8"?>
<s:Envelope xmlns:s="http://schemas.xmlsoap.org/soap/envelope/">
  <s:Body>
    <GetAccountsByCustomerResponse xmlns="http://bankconnect.example/account">
      <GetAccountsByCustomerResult>
        <CustomerId>11111111-1111-1111-1111-111111111111</CustomerId>
        <Accounts>
          <Account>
            <AccountId>aaaaaaaa-1111-1111-1111-111111111111</AccountId>
            <CustomerId>11111111-1111-1111-1111-111111111111</CustomerId>
            <Iban>TR330006100519786457841326</Iban>
            <Currency>TRY</Currency>
            <Balance>25000.00</Balance>
            <Status>ACTIVE</Status>
            <CreatedAt>2026-01-15T09:30:00Z</CreatedAt>
          </Account>
          <Account>
            <AccountId>aaaaaaaa-2222-2222-2222-222222222222</AccountId>
            <CustomerId>11111111-1111-1111-1111-111111111111</CustomerId>
            <Iban>TR330006100519786457841327</Iban>
            <Currency>USD</Currency>
            <Balance>1500.00</Balance>
            <Status>ACTIVE</Status>
            <CreatedAt>2026-01-15T09:30:00Z</CreatedAt>
          </Account>
        </Accounts>
      </GetAccountsByCustomerResult>
    </GetAccountsByCustomerResponse>
  </s:Body>
</s:Envelope>`

const transferResponse = `<?xml version="1.0" encoding="utf-8"?>
<s:Envelope xmlns:s="http://schemas.xmlsoap.org/soap/envelope/">
  <s:Body>
    <TransferMoneyResponse xmlns="http://bankconnect.example/transfer">
      <TransferMoneyResult>
        <TransactionId>9b1deb4d-3b7d-4bad-9bdd-2b0d7b3dcb6d</TransactionId>
        <Status>PENDING</Status>
        <CreatedAt>2026-11-28T16:45:00Z</CreatedAt>
      </TransferMoneyResult>
    </TransferMoneyResponse>
  </s:Body>
</s:Envelope>`

const statusResponse = `<?xml version="1.0" encoding="utf-8"?>
<s:Envelope xmlns:s="http://schemas.xmlsoap.org/soap/envelope/">
  <s:Body>
    <GetTransferStatusResponse xmlns="http://bankconnect.example/transfer">
      <GetTransferStatusResult>
        <TransactionId>cccccccc-1111-1111-1111-111111111111</TransactionId>
        <Status>FAILED</Status>
        <FailureReason>Insufficient funds.</FailureReason>
        <UpdatedAt>2026-01-20T14:00:05Z</UpdatedAt>
      </GetTransferStatusResult>
    </GetTransferStatusResponse>
  </s:Body>
</s:Envelope>`

const historyResponse = `<?xml version="1.0" encoding="utf-8"?>
<s:Envelope xmlns:s="http://schemas.xmlsoap.org/soap/envelope/">
  <s:Body>
    <GetTransactionHistoryResponse xmlns="http://bankconnect.example/transfer">
      <GetTransactionHistoryResult>
        <Transactions>
          <TransactionItem>
            <TransactionId>cccccccc-1111-1111-1111-111111111111</TransactionId>
            <IdempotencyKey>dddddddd-1111-1111-1111-111111111111</IdempotencyKey>
            <FromIban>TR330006100519786457841326</FromIban>
            <ToIban>TR330006100519786457841328</ToIban>
            <Amount>500.00</Amount>
            <Currency>TRY</Currency>
            <Description>Demo initial rent payment</Description>
            <Status>COMPLETED</Status>
            <CreatedAt>2026-01-20T14:00:00Z</CreatedAt>
          </TransactionItem>
        </Transactions>
      </GetTransactionHistoryResult>
    </GetTransactionHistoryResponse>
  </s:Body>
</s:Envelope>`

const faultResponse = `<?xml version="1.0" encoding="utf-8"?>
<s:Envelope xmlns:s="http://schemas.xmlsoap.org/soap/envelope/">
  <s:Body>
    <s:Fault>
      <faultcode>s:Client</faultcode>
      <faultstring>Customer with email 'missing@bankconnect.example' was not found.</faultstring>
      <detail>
        <BankFault xmlns="http://bankconnect.example/faults">
          <Code>CUSTOMER_NOT_FOUND</Code>
          <Message>Customer with email 'missing@bankconnect.example' was not found.</Message>
          <CorrelationId>corr-from-fault</CorrelationId>
        </BankFault>
      </detail>
    </s:Fault>
  </s:Body>
</s:Envelope>`

function mockResponse(body: string, status = 200, correlationId?: string): Response {
  return {
    ok: status >= 200 && status < 300,
    status,
    headers: {
      get: (name: string) =>
        name.toLowerCase() === 'x-correlation-id' ? (correlationId ?? null) : null,
    },
    text: async () => body,
  } as unknown as Response
}

describe('buildEnvelope', () => {
  it('includes the namespace, operation, request wrapper, and escaped values', () => {
    const envelope = buildEnvelope(NAMESPACES.customer, 'Login', [
      { name: 'Email', value: `a&b<c>"d"'e` },
      { name: 'Password', value: 'secret' },
    ])

    expect(envelope).toContain('xmlns:svc="http://bankconnect.example/customer"')
    expect(envelope).toContain('<svc:Login>')
    expect(envelope).toContain('<svc:request>')
    expect(envelope).toContain(
      '<svc:Email>a&amp;b&lt;c&gt;&quot;d&quot;&apos;e</svc:Email>',
    )
    expect(envelope).toContain('<svc:Password>secret</svc:Password>')
  })

  it('omits optional fields that have no value', () => {
    const envelope = buildEnvelope(NAMESPACES.transfer, 'TransferMoney', [
      { name: 'Amount', value: '10.00' },
      { name: 'Description', value: undefined, optional: true },
      { name: 'CustomerId', value: '', optional: true },
    ])

    expect(envelope).not.toContain('Description')
    expect(envelope).not.toContain('CustomerId')
  })
})

describe('callSoap integration', () => {
  beforeEach(() => {
    localStorage.clear()
    vi.stubGlobal('fetch', vi.fn())
  })

  afterEach(() => {
    localStorage.clear()
    vi.unstubAllGlobals()
    vi.restoreAllMocks()
  })

  it('posts SOAP 1.1 headers and parses a login response', async () => {
    const fetchMock = vi.mocked(fetch)
    fetchMock.mockResolvedValue(mockResponse(loginResponse, 200, 'corr-response'))

    const result = await login('ayse.yilmaz@bankconnect.example', 'Demo1234!')

    expect(result.customer.customerId).toBe('11111111-1111-1111-1111-111111111111')
    expect(result.customer.firstName).toBe('Ayse')
    expect(result.customer.createdAt).toBe('2026-01-15T09:00:00.000Z')
    expect(result.accessToken).toBe('test-access-token')
    expect(result.tokenType).toBe('Bearer')
    expect(result.expiresAtUtc).toBe('2026-01-15T17:00:00.000Z')

    expect(fetchMock).toHaveBeenCalledTimes(1)
    const [url, init] = fetchMock.mock.calls[0]
    expect(url).toBe('http://localhost:5080/CustomerService.svc')
    expect(init?.method).toBe('POST')
    expect(init?.credentials).toBe('omit')

    const headers = init?.headers as Record<string, string>
    expect(headers['Content-Type']).toBe('text/xml; charset=utf-8')
    expect(headers.SOAPAction).toBe(
      'http://bankconnect.example/customer/CustomerService/Login',
    )
    expect(headers.Accept).toBe('text/xml')
    expect(headers.Authorization).toBeUndefined()
    expect(headers['X-Correlation-ID']).toMatch(
      /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i,
    )

    const body = init?.body as string
    expect(body).toContain('<svc:Login>')
    expect(body).toContain('<svc:Email>ayse.yilmaz@bankconnect.example</svc:Email>')
    expect(body).toContain('<svc:Password>Demo1234!</svc:Password>')
  })

  it('sends a stored access token as a Bearer authorization header', async () => {
    localStorage.setItem(ACCESS_TOKEN_STORAGE_KEY, 'stored-token')
    const fetchMock = vi.mocked(fetch)
    fetchMock.mockResolvedValue(mockResponse(accountsResponse))

    await getAccountsByCustomer('11111111-1111-1111-1111-111111111111')

    const [, init] = fetchMock.mock.calls[0]
    const headers = init?.headers as Record<string, string>
    expect(headers.Authorization).toBe('Bearer stored-token')
  })

  it('parses the accounts list by local name', async () => {
    vi.mocked(fetch).mockResolvedValue(mockResponse(accountsResponse))

    const accounts = await getAccountsByCustomer('11111111-1111-1111-1111-111111111111')

    expect(accounts).toHaveLength(2)
    expect(accounts[0]).toMatchObject({
      iban: 'TR330006100519786457841326',
      currency: 'TRY',
      balance: 25000,
    })
    expect(accounts[1]).toMatchObject({ currency: 'USD', balance: 1500 })
  })

  it('parses transfer, status, and history responses', async () => {
    const fetchMock = vi.mocked(fetch)

    fetchMock.mockResolvedValueOnce(mockResponse(transferResponse))
    const transfer = await transferMoney({
      idempotencyKey: 'f47ac10b-58cc-4372-a567-0e02b2c3d479',
      fromIban: 'TR33 0006 1005 1978 6457 8413 26',
      toIban: 'TR33 0006 1005 1978 6457 8413 28',
      amount: 1250,
      currency: 'try',
      description: 'Invoice',
    })
    expect(transfer).toMatchObject({
      transactionId: '9b1deb4d-3b7d-4bad-9bdd-2b0d7b3dcb6d',
      status: 'PENDING',
    })

    fetchMock.mockResolvedValueOnce(mockResponse(statusResponse))
    const status = await getTransferStatus('cccccccc-1111-1111-1111-111111111111')
    expect(status).toMatchObject({
      status: 'FAILED',
      failureReason: 'Insufficient funds.',
    })

    fetchMock.mockResolvedValueOnce(mockResponse(historyResponse))
    const history = await getTransactionHistory({
      customerId: '11111111-1111-1111-1111-111111111111',
      status: 'COMPLETED',
    })
    expect(history).toHaveLength(1)
    expect(history[0]).toMatchObject({
      amount: 500,
      description: 'Demo initial rent payment',
      status: 'COMPLETED',
    })
  })

  it('parses a BankFault detail into a SoapFaultError', async () => {
    vi.mocked(fetch).mockResolvedValue(mockResponse(faultResponse, 500, 'header-corr'))

    await expect(
      login('missing@bankconnect.example', 'demo'),
    ).rejects.toMatchObject({
      code: 'CUSTOMER_NOT_FOUND',
      message: "Customer with email 'missing@bankconnect.example' was not found.",
      correlationId: 'corr-from-fault',
      httpStatus: 500,
    })
  })

  it('turns an HTTP error without a BankFault into a generic safe error', async () => {
    vi.mocked(fetch).mockResolvedValue(
      mockResponse('<html><body>Bad gateway</body></html>', 502, 'header-corr'),
    )

    const error = await login('ayse.yilmaz@bankconnect.example', 'demo').catch(
      (caught: unknown) => caught,
    )

    expect(error).toBeInstanceOf(SoapFaultError)
    expect(error).toMatchObject({
      code: 'HTTP_ERROR',
      message: 'The API returned HTTP 502.',
      httpStatus: 502,
      correlationId: 'header-corr',
    })
  })

  it('reports an unreachable API as a network error', async () => {
    vi.mocked(fetch).mockRejectedValue(new TypeError('Failed to fetch'))

    await expect(
      login('ayse.yilmaz@bankconnect.example', 'demo'),
    ).rejects.toMatchObject({
      code: 'NETWORK_ERROR',
    })
  })
})
