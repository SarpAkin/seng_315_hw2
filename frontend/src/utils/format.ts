import type { Account } from '../api/types'

const moneyFormatters = new Map<string, Intl.NumberFormat>()

export function formatMoney(amount: number, currency: string): string {
  const code = currency.trim().toUpperCase() || 'TRY'
  let formatter = moneyFormatters.get(code)

  if (!formatter) {
    try {
      formatter = new Intl.NumberFormat(undefined, {
        style: 'currency',
        currency: code,
        minimumFractionDigits: 2,
        maximumFractionDigits: 2,
      })
    } catch {
      formatter = new Intl.NumberFormat(undefined, {
        minimumFractionDigits: 2,
        maximumFractionDigits: 2,
      })
    }
    moneyFormatters.set(code, formatter)
  }

  return formatter.format(amount)
}

export function formatDate(value: string | Date | undefined): string {
  if (!value) {
    return '—'
  }

  const date = value instanceof Date ? value : new Date(value)
  if (Number.isNaN(date.getTime())) {
    return '—'
  }

  return new Intl.DateTimeFormat(undefined, {
    dateStyle: 'medium',
    timeStyle: 'short',
  }).format(date)
}

export function formatIban(iban: string): string {
  const normalized = iban.replace(/\s+/g, '').toUpperCase()
  return normalized.replace(/(.{4})/g, '$1 ').trim()
}

export function toCents(amount: number): number {
  return Math.round(amount * 100)
}

export function fromCents(cents: number): number {
  return cents / 100
}

export function sumByCurrency(accounts: Account[]): Array<{ currency: string; total: number }> {
  const totals = new Map<string, number>()

  for (const account of accounts) {
    const currency = account.currency.trim().toUpperCase()
    totals.set(currency, (totals.get(currency) ?? 0) + toCents(account.balance))
  }

  return Array.from(totals, ([currency, cents]) => ({
    currency,
    total: fromCents(cents),
  })).sort((left, right) => left.currency.localeCompare(right.currency))
}

export function formatAmountInput(amount: number): string {
  return Number.isFinite(amount) ? amount.toFixed(2) : '0.00'
}
