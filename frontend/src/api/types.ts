export type Currency = 'TRY' | 'USD' | 'EUR'

export type TransactionStatus = 'PENDING' | 'COMPLETED' | 'FAILED'

export interface Customer {
  customerId: string
  firstName: string
  lastName: string
  email: string
  phoneNumber: string
  createdAt: string
  updatedAt: string
}

export interface LoginResult {
  customer: Customer
  accessToken: string
  tokenType: string
  expiresAtUtc: string
}

export interface CreateCustomerInput {
  firstName: string
  lastName: string
  email: string
  phoneNumber: string
  password: string
}

export interface UpdateCustomerInput {
  customerId: string
  firstName: string
  lastName: string
  email: string
  phoneNumber: string
}

export interface Account {
  accountId: string
  customerId: string
  iban: string
  currency: string
  balance: number
  status: string
  createdAt: string
}

export interface Balance {
  iban: string
  balance: number
  currency: string
  status: string
  updatedAt: string
}

export interface OpenAccountInput {
  customerId: string
  currency: string
  initialDeposit: number
}

export interface TransferResult {
  transactionId: string
  status: string
  createdAt: string
}

export interface TransferStatus {
  transactionId: string
  status: string
  failureReason?: string
  updatedAt: string
}

export interface TransferMoneyInput {
  idempotencyKey: string
  fromIban: string
  toIban: string
  amount: number
  currency: string
  description?: string
}

export interface TransactionItem {
  transactionId: string
  idempotencyKey: string
  fromIban: string
  toIban: string
  amount: number
  currency: string
  description?: string
  status: string
  failureReason?: string
  createdAt: string
}

export interface TransactionHistoryInput {
  customerId?: string
  iban?: string
  fromDate?: string
  toDate?: string
  status?: string
}
