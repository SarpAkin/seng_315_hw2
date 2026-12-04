import type {
  TransactionHistoryInput,
  TransactionItem,
  TransferMoneyInput,
  TransferResult,
  TransferStatus,
} from './types'
import { callSoap } from './soapClient'
import { SoapFaultError } from './errors'
import { formatAmountInput } from '../utils/format'
import { normalizeCurrency, normalizeIban, normalizeStatus } from '../utils/validation'
import { childNumber, directChildren, optionalText, requiredDate, requiredText } from './xml'

function toIsoString(value: string): string {
  const date = new Date(value)

  if (Number.isNaN(date.getTime())) {
    throw new SoapFaultError('VALIDATION_ERROR', `'${value}' is not a valid date.`)
  }

  return date.toISOString()
}

function mapTransaction(element: Element): TransactionItem {
  return {
    transactionId: requiredText(element, 'TransactionId'),
    idempotencyKey: requiredText(element, 'IdempotencyKey'),
    fromIban: requiredText(element, 'FromIban'),
    toIban: requiredText(element, 'ToIban'),
    amount: childNumber(element, 'Amount'),
    currency: requiredText(element, 'Currency'),
    description: optionalText(element, 'Description'),
    status: requiredText(element, 'Status'),
    failureReason: optionalText(element, 'FailureReason'),
    createdAt: requiredDate(element, 'CreatedAt'),
  }
}

export async function transferMoney(input: TransferMoneyInput): Promise<TransferResult> {
  const payload = await callSoap({
    service: 'transfer',
    operation: 'TransferMoney',
    fields: [
      { name: 'IdempotencyKey', value: input.idempotencyKey.trim() },
      { name: 'FromIban', value: normalizeIban(input.fromIban) },
      { name: 'ToIban', value: normalizeIban(input.toIban) },
      { name: 'Amount', value: formatAmountInput(input.amount) },
      { name: 'Currency', value: normalizeCurrency(input.currency) },
      { name: 'Description', value: input.description?.trim(), optional: true },
    ],
  })

  return {
    transactionId: requiredText(payload, 'TransactionId'),
    status: requiredText(payload, 'Status'),
    createdAt: requiredDate(payload, 'CreatedAt'),
  }
}

export async function getTransferStatus(transactionId: string): Promise<TransferStatus> {
  const payload = await callSoap({
    service: 'transfer',
    operation: 'GetTransferStatus',
    fields: [{ name: 'TransactionId', value: transactionId.trim() }],
  })

  return {
    transactionId: requiredText(payload, 'TransactionId'),
    status: requiredText(payload, 'Status'),
    failureReason: optionalText(payload, 'FailureReason'),
    updatedAt: requiredDate(payload, 'UpdatedAt'),
  }
}

export async function getTransactionHistory(input: TransactionHistoryInput): Promise<TransactionItem[]> {
  const fields: Array<{ name: string; value: string; optional?: boolean }> = []

  if (input.customerId) {
    fields.push({ name: 'CustomerId', value: input.customerId.trim(), optional: true })
  } else if (input.iban) {
    fields.push({ name: 'Iban', value: normalizeIban(input.iban), optional: true })
  }

  if (input.fromDate) {
    fields.push({ name: 'FromDate', value: toIsoString(input.fromDate), optional: true })
  }

  if (input.toDate) {
    fields.push({ name: 'ToDate', value: toIsoString(input.toDate), optional: true })
  }

  if (input.status) {
    fields.push({ name: 'Status', value: normalizeStatus(input.status), optional: true })
  }

  const payload = await callSoap({
    service: 'transfer',
    operation: 'GetTransactionHistory',
    fields,
  })

  const transactionsElement = Array.from(payload.children).find(
    (element) => element.localName === 'Transactions',
  )

  if (!transactionsElement) {
    return []
  }

  return directChildren(transactionsElement, 'TransactionItem').map(mapTransaction)
}
