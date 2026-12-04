import { useEffect, useState, type FormEvent } from 'react'
import { getAccountsByCustomer } from '../api/accountService'
import { describeError } from '../api/errors'
import { getTransactionHistory, getTransferStatus } from '../api/transferService'
import type { Account, TransactionHistoryInput, TransactionItem } from '../api/types'
import { useSession } from '../auth/SessionContext'
import { Alert } from '../components/Alert'
import { Button } from '../components/Button'
import { CopyButton } from '../components/CopyButton'
import { SelectField, TextField } from '../components/Field'
import { Money } from '../components/Money'
import { Spinner } from '../components/Spinner'
import { StatusBadge } from '../components/StatusBadge'
import { formatDate, formatIban } from '../utils/format'
import { TRANSACTION_STATUSES, normalizeIban } from '../utils/validation'

type FaultDetails = ReturnType<typeof describeError>

type Direction = 'outgoing' | 'incoming' | 'internal' | 'unknown'

function startOfDay(value: string): string {
  return new Date(`${value}T00:00:00`).toISOString()
}

function endOfDay(value: string): string {
  return new Date(`${value}T23:59:59.999`).toISOString()
}

function directionFor(
  transaction: TransactionItem,
  scope: string,
  ownedIbans: Set<string>,
): Direction {
  const fromIban = normalizeIban(transaction.fromIban)
  const toIban = normalizeIban(transaction.toIban)

  if (scope === 'customer') {
    const fromOwned = ownedIbans.has(fromIban)
    const toOwned = ownedIbans.has(toIban)

    if (fromOwned && toOwned) {
      return 'internal'
    }
    if (fromOwned) {
      return 'outgoing'
    }
    if (toOwned) {
      return 'incoming'
    }
    return 'unknown'
  }

  const scopeIban = normalizeIban(scope)

  if (fromIban === scopeIban) {
    return toIban === scopeIban ? 'internal' : 'outgoing'
  }
  if (toIban === scopeIban) {
    return 'incoming'
  }
  return 'unknown'
}

function counterpartyFor(transaction: TransactionItem, direction: Direction): string {
  if (direction === 'outgoing') {
    return formatIban(transaction.toIban)
  }
  if (direction === 'incoming') {
    return formatIban(transaction.fromIban)
  }
  if (direction === 'internal') {
    return `${formatIban(transaction.fromIban)} → ${formatIban(transaction.toIban)}`
  }
  return '—'
}

export function TransactionsPage() {
  const { customer } = useSession()
  const customerId = customer?.customerId ?? ''
  const [accounts, setAccounts] = useState<Account[]>([])
  const [scope, setScope] = useState('customer')
  const [status, setStatus] = useState('')
  const [fromDate, setFromDate] = useState('')
  const [toDate, setToDate] = useState('')
  const [transactions, setTransactions] = useState<TransactionItem[]>([])
  const [loading, setLoading] = useState(true)
  const [error, setError] = useState<FaultDetails | null>(null)
  const [filterError, setFilterError] = useState<string | null>(null)
  const [refreshingId, setRefreshingId] = useState<string | null>(null)
  const [rowErrors, setRowErrors] = useState<Record<string, FaultDetails>>({})

  useEffect(() => {
    if (!customer) {
      return
    }

    let cancelled = false
    setLoading(true)
    setError(null)

    Promise.all([
      getAccountsByCustomer(customer.customerId),
      getTransactionHistory({ customerId: customer.customerId }),
    ])
      .then(([nextAccounts, nextTransactions]) => {
        if (!cancelled) {
          setAccounts(nextAccounts)
          setTransactions(nextTransactions)
        }
      })
      .catch((caught: unknown) => {
        if (!cancelled) {
          setError(describeError(caught))
        }
      })
      .finally(() => {
        if (!cancelled) {
          setLoading(false)
        }
      })

    return () => {
      cancelled = true
    }
  }, [customer])

  const applyFilters = async (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault()
    setError(null)
    setFilterError(null)

    if (!customerId) {
      setError({ code: 'VALIDATION_ERROR', message: 'No active customer session.' })
      return
    }

    if (fromDate && toDate && fromDate > toDate) {
      setFilterError('From date cannot be later than To date.')
      return
    }

    const input: TransactionHistoryInput = {}

    if (scope === 'customer') {
      input.customerId = customerId
    } else if (scope) {
      input.iban = scope
    }

    if (status) {
      input.status = status
    }
    if (fromDate) {
      input.fromDate = startOfDay(fromDate)
    }
    if (toDate) {
      input.toDate = endOfDay(toDate)
    }

    setLoading(true)
    try {
      setTransactions(await getTransactionHistory(input))
    } catch (caught) {
      setError(describeError(caught))
    } finally {
      setLoading(false)
    }
  }

  const refreshStatus = async (transaction: TransactionItem) => {
    setRefreshingId(transaction.transactionId)
    setRowErrors((current) => {
      const next = { ...current }
      delete next[transaction.transactionId]
      return next
    })

    try {
      const nextStatus = await getTransferStatus(transaction.transactionId)
      setTransactions((current) =>
        current.map((item) =>
          item.transactionId === transaction.transactionId
            ? { ...item, status: nextStatus.status, failureReason: nextStatus.failureReason }
            : item,
        ),
      )
    } catch (caught) {
      setRowErrors((current) => ({
        ...current,
        [transaction.transactionId]: describeError(caught),
      }))
    } finally {
      setRefreshingId(null)
    }
  }

  const ownedIbans = new Set(accounts.map((account) => normalizeIban(account.iban)))

  return (
    <div className="page">
      <header className="page-header">
        <div>
          <p className="eyebrow">Transactions</p>
          <h1>Transaction history</h1>
          <p className="muted">Newest first. History has no server-side pagination.</p>
        </div>
      </header>

      <section className="card">
        <form className="filter-grid" onSubmit={applyFilters}>
          <SelectField
            id="scope"
            label="Scope"
            value={scope}
            onChange={(event) => setScope(event.target.value)}
          >
            <option value="customer">All customer accounts</option>
            {accounts.map((account) => (
              <option key={account.accountId} value={account.iban}>
                {account.currency} · {formatIban(account.iban)}
              </option>
            ))}
          </SelectField>

          <SelectField
            id="status"
            label="Status"
            value={status}
            onChange={(event) => setStatus(event.target.value)}
          >
            <option value="">All statuses</option>
            {TRANSACTION_STATUSES.map((value) => (
              <option key={value} value={value}>
                {value}
              </option>
            ))}
          </SelectField>

          <TextField
            id="fromDate"
            label="From date"
            type="date"
            value={fromDate}
            onChange={(event) => setFromDate(event.target.value)}
          />

          <TextField
            id="toDate"
            label="To date"
            type="date"
            value={toDate}
            onChange={(event) => setToDate(event.target.value)}
          />

          <div className="filter-actions">
            <Button type="submit" loading={loading}>
              Apply
            </Button>
          </div>
        </form>

        {filterError ? <Alert tone="warning">{filterError}</Alert> : null}
      </section>

      {error ? (
        <Alert tone="error" code={error.code} correlationId={error.correlationId}>
          {error.message}
        </Alert>
      ) : null}

      {loading ? (
        <Spinner label="Loading transactions…" />
      ) : transactions.length === 0 ? (
        <section className="card empty-state">
          <h2>No transactions found</h2>
          <p className="muted">Try a wider date range or a different scope.</p>
        </section>
      ) : (
        <section className="card table-card">
          <div className="table-wrap">
            <table>
              <thead>
                <tr>
                  <th scope="col">Created</th>
                  <th scope="col">Direction</th>
                  <th scope="col">Counterparty</th>
                  <th scope="col">Amount</th>
                  <th scope="col">Status</th>
                  <th scope="col">Details</th>
                  <th scope="col">Transaction ID</th>
                </tr>
              </thead>
              <tbody>
                {transactions.map((transaction) => {
                  const direction = directionFor(transaction, scope, ownedIbans)
                  const terminal = transaction.status.toUpperCase() !== 'PENDING'

                  return (
                    <tr key={transaction.transactionId}>
                      <td>{formatDate(transaction.createdAt)}</td>
                      <td>
                        <span className={`direction direction-${direction}`}>{direction}</span>
                      </td>
                      <td>{counterpartyFor(transaction, direction)}</td>
                      <td>
                        <Money amount={transaction.amount} currency={transaction.currency} />
                      </td>
                      <td>
                        <StatusBadge status={transaction.status} />
                      </td>
                      <td>
                        <div className="table-details">
                          {transaction.description ? <span>{transaction.description}</span> : null}
                          {transaction.failureReason ? (
                            <span className="failure-reason">{transaction.failureReason}</span>
                          ) : null}
                          {!terminal ? (
                            <Button
                              variant="ghost"
                              className="btn-small"
                              onClick={() => void refreshStatus(transaction)}
                              loading={refreshingId === transaction.transactionId}
                            >
                              Refresh status
                            </Button>
                          ) : null}
                          {rowErrors[transaction.transactionId] ? (
                            <Alert
                              tone="error"
                              code={rowErrors[transaction.transactionId].code}
                              correlationId={rowErrors[transaction.transactionId].correlationId}
                            >
                              {rowErrors[transaction.transactionId].message}
                            </Alert>
                          ) : null}
                        </div>
                      </td>
                      <td>
                        <div className="table-id">
                          <code>{transaction.transactionId}</code>
                          <CopyButton value={transaction.transactionId} label="Copy" />
                        </div>
                      </td>
                    </tr>
                  )
                })}
              </tbody>
            </table>
          </div>
        </section>
      )}
    </div>
  )
}
