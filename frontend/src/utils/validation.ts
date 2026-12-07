export const SUPPORTED_CURRENCIES = ['TRY', 'USD', 'EUR'] as const

export const TRANSACTION_STATUSES = ['PENDING', 'COMPLETED', 'FAILED'] as const

export const MAX_LENGTHS = {
  firstName: 100,
  lastName: 100,
  email: 320,
  phoneNumber: 32,
  description: 500,
  password: 128,
} as const

export const MIN_PASSWORD_LENGTH = 8

const IBAN_REGEX = /^[A-Z]{2}[0-9]{2}[A-Z0-9]{11,30}$/
const EMAIL_REGEX = /^[^@\s]+@[^@\s]+\.[^@\s]+$/
const GUID_REGEX = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i

export function normalizeIban(value: string): string {
  return value.replace(/\s+/g, '').trim().toUpperCase()
}

export function normalizeCurrency(value: string): string {
  return value.trim().toUpperCase()
}

export function normalizeStatus(value: string): string {
  return value.trim().toUpperCase()
}

export function isValidIban(value: string): boolean {
  const normalized = normalizeIban(value)
  return normalized.length >= 15 && normalized.length <= 34 && IBAN_REGEX.test(normalized)
}

export function isValidEmail(value: string): boolean {
  return EMAIL_REGEX.test(value.trim())
}

export function isValidGuid(value: string): boolean {
  return GUID_REGEX.test(value.trim())
}

export function isValidCurrency(value: string): boolean {
  return (SUPPORTED_CURRENCIES as readonly string[]).includes(normalizeCurrency(value))
}

export function isPositiveAmount(value: number): boolean {
  return Number.isFinite(value) && value > 0
}

export function validateCustomerFields(input: {
  firstName: string
  lastName: string
  email: string
  phoneNumber: string
}): string | null {
  if (!input.firstName.trim()) {
    return 'First name is required.'
  }
  if (input.firstName.trim().length > MAX_LENGTHS.firstName) {
    return `First name must be at most ${MAX_LENGTHS.firstName} characters.`
  }
  if (!input.lastName.trim()) {
    return 'Last name is required.'
  }
  if (input.lastName.trim().length > MAX_LENGTHS.lastName) {
    return `Last name must be at most ${MAX_LENGTHS.lastName} characters.`
  }
  if (!isValidEmail(input.email)) {
    return 'Enter a valid email address.'
  }
  if (input.email.trim().length > MAX_LENGTHS.email) {
    return `Email must be at most ${MAX_LENGTHS.email} characters.`
  }
  if (!input.phoneNumber.trim()) {
    return 'Phone number is required.'
  }
  if (input.phoneNumber.trim().length > MAX_LENGTHS.phoneNumber) {
    return `Phone number must be at most ${MAX_LENGTHS.phoneNumber} characters.`
  }

  return null
}

export function validatePassword(value: string): string | null {
  if (!value) {
    return 'Password is required.'
  }
  if (value.length < MIN_PASSWORD_LENGTH) {
    return `Password must be at least ${MIN_PASSWORD_LENGTH} characters.`
  }
  if (value.length > MAX_LENGTHS.password) {
    return `Password must be at most ${MAX_LENGTHS.password} characters.`
  }

  return null
}

export function validateTransferFields(input: {
  fromIban: string
  toIban: string
  amount: number
  description?: string
}): string | null {
  if (!isValidIban(input.fromIban)) {
    return 'Select a valid source account.'
  }
  if (!isValidIban(input.toIban)) {
    return 'Enter a valid destination IBAN.'
  }
  if (normalizeIban(input.fromIban) === normalizeIban(input.toIban)) {
    return 'Source and destination IBANs must be different.'
  }
  if (!isPositiveAmount(input.amount)) {
    return 'Amount must be greater than zero.'
  }
  if (input.description && input.description.length > MAX_LENGTHS.description) {
    return `Description must be at most ${MAX_LENGTHS.description} characters.`
  }

  return null
}
