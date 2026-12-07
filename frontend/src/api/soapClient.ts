import {
  ACCESS_TOKEN_STORAGE_KEY,
  SERVICES,
  SOAP_BASE_URL,
  endpointUrl,
  soapAction,
} from './config'
import { SoapFaultError } from './errors'
import { childText, escapeXml, firstByLocalName, parseXml } from './xml'
import { createId } from '../utils/idempotency'
import { notifySessionExpired } from '../auth/sessionEvents'

const SOAP_ENVELOPE_NAMESPACE = 'http://schemas.xmlsoap.org/soap/envelope/'
const REQUEST_TIMEOUT_MS = 20_000

export type SoapService = 'customer' | 'account' | 'transfer'

export interface SoapField {
  name: string
  value: string | number | null | undefined
  optional?: boolean
}

export interface SoapCall {
  service: SoapService
  operation: string
  fields: SoapField[]
}

function getStoredAccessToken(): string | null {
  try {
    return localStorage.getItem(ACCESS_TOKEN_STORAGE_KEY)
  } catch {
    return null
  }
}

export function buildEnvelope(namespace: string, operation: string, fields: SoapField[]): string {
  const renderedFields = fields
    .filter((field) => {
      if (!field.optional) {
        return true
      }

      return field.value !== undefined && field.value !== null && String(field.value).length > 0
    })
    .map((field) => {
      const value = field.value === undefined || field.value === null ? '' : String(field.value)
      return `<svc:${field.name}>${escapeXml(value)}</svc:${field.name}>`
    })
    .join('')

  return [
    '<?xml version="1.0" encoding="utf-8"?>',
    `<soapenv:Envelope xmlns:soapenv="${SOAP_ENVELOPE_NAMESPACE}" xmlns:svc="${namespace}">`,
    '  <soapenv:Header/>',
    '  <soapenv:Body>',
    `    <svc:${operation}>`,
    '      <svc:request>',
    renderedFields,
    '      </svc:request>',
    `    </svc:${operation}>`,
    '  </soapenv:Body>',
    '</soapenv:Envelope>',
  ].join('\n')
}

export async function callSoap(call: SoapCall): Promise<Element> {
  const definition = SERVICES[call.service]
  const envelope = buildEnvelope(definition.namespace, call.operation, call.fields)
  const controller = new AbortController()
  const timeout = setTimeout(() => controller.abort(), REQUEST_TIMEOUT_MS)
  const accessToken = getStoredAccessToken()

  let response: Response
  try {
    response = await fetch(endpointUrl(call.service), {
      method: 'POST',
      mode: 'cors',
      credentials: 'omit',
      signal: controller.signal,
      headers: {
        'Content-Type': 'text/xml; charset=utf-8',
        SOAPAction: soapAction(call.service, call.operation),
        Accept: 'text/xml',
        'X-Correlation-ID': createId(),
        ...(accessToken ? { Authorization: `Bearer ${accessToken}` } : {}),
      },
      body: envelope,
    })
  } catch (error) {
    const timedOut = error instanceof DOMException && error.name === 'AbortError'
    throw new SoapFaultError(
      'NETWORK_ERROR',
      timedOut
        ? `The request to ${SOAP_BASE_URL} timed out after ${REQUEST_TIMEOUT_MS / 1000} seconds.`
        : `Could not reach the BankConnect API at ${SOAP_BASE_URL}. Check that it is running and that CORS allows this origin.`,
    )
  } finally {
    clearTimeout(timeout)
  }

  const responseCorrelationId = response.headers.get('X-Correlation-ID') ?? undefined
  const body = await response.text()

  let document: Document
  try {
    document = parseXml(body)
  } catch (error) {
    if (!response.ok) {
      throw new SoapFaultError(
        'HTTP_ERROR',
        `The API returned HTTP ${response.status} with an unreadable response.`,
        { httpStatus: response.status, correlationId: responseCorrelationId },
      )
    }

    throw error
  }

  const fault = parseFault(document, responseCorrelationId, response.status)
  if (fault) {
    if (fault.code === 'UNAUTHENTICATED') {
      notifySessionExpired()
    }
    throw fault
  }

  if (!response.ok) {
    throw new SoapFaultError('HTTP_ERROR', `The API returned HTTP ${response.status}.`, {
      httpStatus: response.status,
      correlationId: responseCorrelationId,
    })
  }

  return extractPayload(document, call.operation)
}

function parseFault(
  document: Document,
  responseCorrelationId: string | undefined,
  httpStatus: number,
): SoapFaultError | null {
  const faultElement = firstByLocalName(document, 'Fault')
  if (!faultElement) {
    return null
  }

  const faultString = childText(faultElement, 'faultstring') ?? 'The server returned a SOAP fault.'
  const bankFault = firstByLocalName(faultElement, 'BankFault')

  if (!bankFault) {
    return new SoapFaultError('SOAP_FAULT', faultString, {
      httpStatus,
      correlationId: responseCorrelationId,
    })
  }

  return new SoapFaultError(
    childText(bankFault, 'Code') || 'INTERNAL_ERROR',
    childText(bankFault, 'Message') || faultString,
    {
      httpStatus,
      correlationId: childText(bankFault, 'CorrelationId') ?? responseCorrelationId,
    },
  )
}

function extractPayload(document: Document, operation: string): Element {
  const responseElement = firstByLocalName(document, `${operation}Response`)

  if (!responseElement) {
    throw new SoapFaultError(
      'INVALID_RESPONSE',
      `The server response did not contain the expected '${operation}Response' element.`,
    )
  }

  const resultElement = Array.from(responseElement.children).find(
    (element) => element.localName === `${operation}Result`,
  )

  return resultElement ?? responseElement
}
