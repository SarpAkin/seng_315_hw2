import type { Account, Balance, OpenAccountInput } from './types'
import { callSoap } from './soapClient'
import { SoapFaultError } from './errors'
import { formatAmountInput } from '../utils/format'
import { normalizeCurrency, normalizeIban } from '../utils/validation'
import { childNumber, directChildren, requiredDate, requiredText } from './xml'

function mapAccount(element: Element): Account {
  return {
    accountId: requiredText(element, 'AccountId'),
    customerId: requiredText(element, 'CustomerId'),
    iban: requiredText(element, 'Iban'),
    currency: requiredText(element, 'Currency'),
    balance: childNumber(element, 'Balance'),
    status: requiredText(element, 'Status'),
    createdAt: requiredDate(element, 'CreatedAt'),
  }
}

export async function openAccount(input: OpenAccountInput): Promise<Account> {
  const payload = await callSoap({
    service: 'account',
    operation: 'OpenAccount',
    fields: [
      { name: 'CustomerId', value: input.customerId.trim() },
      { name: 'Currency', value: normalizeCurrency(input.currency) },
      { name: 'InitialDeposit', value: formatAmountInput(input.initialDeposit), optional: true },
    ],
  })

  const accountElement = Array.from(payload.children).find((element) => element.localName === 'Account')

  if (!accountElement) {
    throw new SoapFaultError('INVALID_RESPONSE', 'The server response did not contain account details.')
  }

  return mapAccount(accountElement)
}

export async function getBalance(iban: string): Promise<Balance> {
  const payload = await callSoap({
    service: 'account',
    operation: 'GetBalance',
    fields: [{ name: 'Iban', value: normalizeIban(iban) }],
  })

  return {
    iban: requiredText(payload, 'Iban'),
    balance: childNumber(payload, 'Balance'),
    currency: requiredText(payload, 'Currency'),
    status: requiredText(payload, 'Status'),
    updatedAt: requiredDate(payload, 'UpdatedAt'),
  }
}

export async function getAccountsByCustomer(customerId: string): Promise<Account[]> {
  const payload = await callSoap({
    service: 'account',
    operation: 'GetAccountsByCustomer',
    fields: [{ name: 'CustomerId', value: customerId.trim() }],
  })

  const accountsElement = Array.from(payload.children).find((element) => element.localName === 'Accounts')

  if (!accountsElement) {
    return []
  }

  return directChildren(accountsElement, 'Account').map(mapAccount)
}
