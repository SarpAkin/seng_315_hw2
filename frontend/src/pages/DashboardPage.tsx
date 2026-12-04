import { useCallback, useEffect, useState } from 'react'
import { Link } from 'react-router-dom'
import { getAccountsByCustomer, getBalance } from '../api/accountService'
import { getCustomer } from '../api/customerService'
import { describeError } from '../api/errors'
import type { Account, Customer } from '../api/types'
import { useSession } from '../auth/SessionContext'
import { Alert } from '../components/Alert'
import { Button } from '../components/Button'
import { CopyButton } from '../components/CopyButton'
import { Money } from '../components/Money'
import { Spinner } from '../components/Spinner'
import { StatusBadge } from '../components/StatusBadge'
import { formatDate, formatIban, formatMoney, sumByCurrency } from '../utils/format'

type FaultDetails = ReturnType<typeof describeError>

export function DashboardPage() {
  const { customer } = useSession()
  const customerId = customer?.customerId ?? ''
  const [profile, setProfile] = useState<Customer | null>(customer)
  const [accounts, setAccounts] = useState<Account[]>([])
  const [loading, setLoading] = useState(true)
  const [error, setError] = useState<FaultDetails | null>(null)
  const [refreshingAccountId, setRefreshingAccountId] = useState<string | null>(null)
  const [accountErrors, setAccountErrors] = useState<Record<string, FaultDetails>>({})

  const loadDashboard = useCallback(async () => {
    if (!customerId) {
      return
    }

    setLoading(true)
    setError(null)

    try {
      const [nextProfile, nextAccounts] = await Promise.all([
        getCustomer(customerId),
        getAccountsByCustomer(customerId),
      ])
      setProfile(nextProfile)
      setAccounts(nextAccounts)
    } catch (caught) {
      setError(describeError(caught))
    } finally {
      setLoading(false)
    }
  }, [customerId])

  useEffect(() => {
    void loadDashboard()
  }, [loadDashboard])

  const checkBalance = async (account: Account) => {
    setRefreshingAccountId(account.accountId)
    setAccountErrors((current) => {
      const next = { ...current }
      delete next[account.accountId]
      return next
    })

    try {
      const balance = await getBalance(account.iban)
      setAccounts((current) =>
        current.map((item) =>
          item.accountId === account.accountId
            ? {
                ...item,
                balance: balance.balance,
                currency: balance.currency,
                status: balance.status,
              }
            : item,
        ),
      )
    } catch (caught) {
      setAccountErrors((current) => ({
        ...current,
        [account.accountId]: describeError(caught),
      }))
    } finally {
      setRefreshingAccountId(null)
    }
  }

  const totals = sumByCurrency(accounts)

  return (
    <div className="page">
      <header className="page-header">
        <div>
          <p className="eyebrow">Dashboard</p>
          <h1>
            Hello, {profile?.firstName ?? customer?.firstName ?? 'there'}
          </h1>
          <p className="muted">
            Customer ID <code>{customerId}</code>
          </p>
        </div>
        <div className="button-row">
          <Button variant="secondary" onClick={() => void loadDashboard()} loading={loading}>
            Refresh
          </Button>
          <Link className="btn btn-secondary" to="/accounts/open">
            Open account
          </Link>
          <Link className="btn btn-primary" to="/transactions">
            View transactions
          </Link>
        </div>
      </header>

      {error ? (
        <Alert tone="error" code={error.code} correlationId={error.correlationId}>
          {error.message}
        </Alert>
      ) : null}

      {loading ? (
        <Spinner label="Loading accounts…" />
      ) : accounts.length === 0 ? (
        <section className="card empty-state">
          <h2>No accounts yet</h2>
          <p className="muted">Open your first account to start moving money in the demo.</p>
          <Link className="btn btn-primary" to="/accounts/open">
            Open your first account
          </Link>
        </section>
      ) : (
        <>
          <section className="summary-grid" aria-label="Totals by currency">
            {totals.map((total) => (
              <div className="summary-card" key={total.currency}>
                <span className="eyebrow">{total.currency} total</span>
                <strong>{formatMoney(total.total, total.currency)}</strong>
              </div>
            ))}
          </section>

          <section className="account-grid" aria-label="Accounts">
            {accounts.map((account) => (
              <article className="card account-card" key={account.accountId}>
                <div className="account-card-head">
                  <span className="account-currency">{account.currency}</span>
                  <StatusBadge status={account.status} />
                </div>

                <p className="account-balance">
                  <Money amount={account.balance} currency={account.currency} />
                </p>

                <div className="iban-row">
                  <code>{formatIban(account.iban)}</code>
                  <CopyButton value={account.iban} label="Copy IBAN" />
                </div>

                <p className="muted">Opened {formatDate(account.createdAt)}</p>

                <div className="button-row">
                  <Link
                    className="btn btn-secondary btn-small"
                    to={`/transfer?from=${encodeURIComponent(account.iban)}`}
                  >
                    New transfer
                  </Link>
                  <Button
                    variant="ghost"
                    className="btn-small"
                    onClick={() => void checkBalance(account)}
                    loading={refreshingAccountId === account.accountId}
                  >
                    Check balance
                  </Button>
                </div>

                {accountErrors[account.accountId] ? (
                  <Alert
                    tone="error"
                    code={accountErrors[account.accountId].code}
                    correlationId={accountErrors[account.accountId].correlationId}
                  >
                    {accountErrors[account.accountId].message}
                  </Alert>
                ) : null}
              </article>
            ))}
          </section>
        </>
      )}
    </div>
  )
}
