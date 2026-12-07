import type { CreateCustomerInput, Customer, LoginResult, UpdateCustomerInput } from './types'
import { callSoap } from './soapClient'
import { SoapFaultError } from './errors'
import { requiredDate, requiredText } from './xml'

function mapCustomer(payload: Element): Customer {
  const customerElement =
    payload.localName === 'Customer'
      ? payload
      : Array.from(payload.children).find((element) => element.localName === 'Customer')

  if (!customerElement) {
    throw new SoapFaultError('INVALID_RESPONSE', 'The server response did not contain customer details.')
  }

  return {
    customerId: requiredText(customerElement, 'CustomerId'),
    firstName: requiredText(customerElement, 'FirstName'),
    lastName: requiredText(customerElement, 'LastName'),
    email: requiredText(customerElement, 'Email'),
    phoneNumber: requiredText(customerElement, 'PhoneNumber'),
    createdAt: requiredDate(customerElement, 'CreatedAt'),
    updatedAt: requiredDate(customerElement, 'UpdatedAt'),
  }
}

export async function login(email: string, password: string): Promise<LoginResult> {
  const payload = await callSoap({
    service: 'customer',
    operation: 'Login',
    fields: [
      { name: 'Email', value: email.trim() },
      { name: 'Password', value: password },
    ],
  })

  return {
    customer: mapCustomer(payload),
    accessToken: requiredText(payload, 'AccessToken'),
    tokenType: requiredText(payload, 'TokenType'),
    expiresAtUtc: requiredDate(payload, 'ExpiresAtUtc'),
  }
}

export async function createCustomer(input: CreateCustomerInput): Promise<Customer> {
  const payload = await callSoap({
    service: 'customer',
    operation: 'CreateCustomer',
    fields: [
      { name: 'FirstName', value: input.firstName.trim() },
      { name: 'LastName', value: input.lastName.trim() },
      { name: 'Email', value: input.email.trim() },
      { name: 'PhoneNumber', value: input.phoneNumber.trim() },
      { name: 'Password', value: input.password },
    ],
  })

  return mapCustomer(payload)
}

export async function getCustomer(customerId: string): Promise<Customer> {
  const payload = await callSoap({
    service: 'customer',
    operation: 'GetCustomer',
    fields: [{ name: 'CustomerId', value: customerId.trim() }],
  })

  return mapCustomer(payload)
}

export async function updateCustomer(input: UpdateCustomerInput): Promise<Customer> {
  const payload = await callSoap({
    service: 'customer',
    operation: 'UpdateCustomer',
    fields: [
      { name: 'CustomerId', value: input.customerId.trim() },
      { name: 'FirstName', value: input.firstName.trim() },
      { name: 'LastName', value: input.lastName.trim() },
      { name: 'Email', value: input.email.trim() },
      { name: 'PhoneNumber', value: input.phoneNumber.trim() },
    ],
  })

  return mapCustomer(payload)
}
