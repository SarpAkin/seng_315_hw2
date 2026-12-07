const rawBaseUrl = import.meta.env.VITE_SOAP_BASE_URL ?? 'http://localhost:5080'

export const SOAP_BASE_URL = rawBaseUrl.replace(/\/+$/, '')

export const NAMESPACES = {
  customer: 'http://bankconnect.example/customer',
  account: 'http://bankconnect.example/account',
  transfer: 'http://bankconnect.example/transfer',
  faults: 'http://bankconnect.example/faults',
} as const

export type ServiceKey = keyof typeof NAMESPACES

interface ServiceDefinition {
  endpoint: string
  namespace: string
  name: string
}

export const SERVICES: Record<'customer' | 'account' | 'transfer', ServiceDefinition> = {
  customer: {
    endpoint: '/CustomerService.svc',
    namespace: NAMESPACES.customer,
    name: 'CustomerService',
  },
  account: {
    endpoint: '/AccountService.svc',
    namespace: NAMESPACES.account,
    name: 'AccountService',
  },
  transfer: {
    endpoint: '/TransferService.svc',
    namespace: NAMESPACES.transfer,
    name: 'TransferService',
  },
}

export function endpointUrl(service: 'customer' | 'account' | 'transfer'): string {
  return `${SOAP_BASE_URL}${SERVICES[service].endpoint}`
}

export function soapAction(service: 'customer' | 'account' | 'transfer', operation: string): string {
  const definition = SERVICES[service]
  return `${definition.namespace}/${definition.name}/${operation}`
}

export const CUSTOMER_STORAGE_KEY = 'bankconnect.customerId'
export const ACCESS_TOKEN_STORAGE_KEY = 'bankconnect.accessToken'
export const TOKEN_EXPIRES_AT_STORAGE_KEY = 'bankconnect.accessTokenExpiresAt'
