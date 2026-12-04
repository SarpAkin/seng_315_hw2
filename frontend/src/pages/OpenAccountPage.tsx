import { useState, type FormEvent } from 'react'
import { Link } from 'react-router-dom'
import { openAccount } from '../api/accountService'
import { describeError } from '../api/errors'
import type { Account } from '../api/types'
import { useSession } from '../auth/SessionContext'
import { Alert } from '../components/Alert'
import { Button } from '../components/Button'
import { CopyButton } from '../components/CopyButton'
import { SelectField, TextField } from '../components/Field'
import { Money } from '../components/Money'
import { StatusBadge } from '../components/StatusBadge'
import { formatIban } from '../utils/format'
import { SUPPORTED_CURRENCIES } from '../utils/validation'

type FaultDetails = ReturnType<typeof describeError>

export function OpenAccountPage() {
  const { customer } = useSession()
  const [currency, setCurrency] = useState('TRY')
  const [initialDeposit, setInitialDeposit] = useState('0.00')
  const [createdAccount, setCreatedAccount] = useState<Account | null>(null)
  const [error, setError] = useState<FaultDetails | null>(null)
  const [pending, setPending] = useState(false)

  const handleSubmit = async (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault()
    setError(null)

    if (!customer) {
      setError({ code: 'VALIDATION_ERROR', message: 'No active customer session.' })
      return
    }

    const deposit = Number(initialDeposit)

    if (initialDeposit.trim() === '' || !Number.isFinite(deposit)) {
      setError({ code: 'VALIDATION_ERROR', message: 'Enter a valid initial deposit.' })
      return
    }

    if (deposit < 0) {
      setError({ code: 'INVALID_AMOUNT', message: 'Initial deposit cannot be negative.' })
      return
    }

    setPending(true)
    try {
      const account = await openAccount({
        customerId: customer.customerId,
        currency,
        initialDeposit: deposit,
      })
      setCreatedAccount(account)
    } catch (caught) {
      setError(describeError(caught))
    } finally {
      setPending(false)
    }
  }

  return (
    <div className="page page-narrow">
      <header className="page-header">
        <div>
          <p className="eyebrow">Accounts</p>
          <h1>Open an account</h1>
          <p className="muted">Create a TRY, USD, or EUR account for the signed-in customer.</p>
        </div>
        <Link className="btn btn-ghost" to="/">
          Back to dashboard
        </Link>
      </header>

      <section className="card">
        <form className="form" onSubmit={handleSubmit} noValidate>
          <TextField
            id="customerId"
            label="Customer ID"
            value={customer?.customerId ?? ''}
            readOnly
            hint="Taken from the current session."
          />

          <SelectField
            id="currency"
            label="Currency"
            value={currency}
            onChange={(event) => setCurrency(event.target.value)}
          >
            {SUPPORTED_CURRENCIES.map((code) => (
              <option key={code} value={code}>
                {code}
              </option>
            ))}
          </SelectField>

          <TextField
            id="initialDeposit"
            label="Initial deposit"
            type="number"
            min="0"
            step="0.01"
            inputMode="decimal"
            value={initialDeposit}
            onChange={(event) => setInitialDeposit(event.target.value)}
            hint="Must be zero or greater, with up to two decimal places."
            required
          />

          {error ? (
            <Alert tone="error" code={error.code} correlationId={error.correlationId}>
              {error.message}
            </Alert>
          ) : null}

          <Button type="submit" loading={pending}>
            Open account
          </Button>
        </form>
      </section>

      {createdAccount ? (
        <section className="card success-card" aria-live="polite">
          <p className="eyebrow">Account opened</p>
          <div className="account-card-head">
            <span className="account-currency">{createdAccount.currency}</span>
            <StatusBadge status={createdAccount.status} />
          </div>
          <p className="account-balance">
            <Money amount={createdAccount.balance} currency={createdAccount.currency} />
          </p>
          <div className="iban-row">
            <code>{formatIban(createdAccount.iban)}</code>
            <CopyButton value={createdAccount.iban} label="Copy IBAN" />
          </div>
          <Link className="btn btn-primary" to="/">
            Back to dashboard
          </Link>
        </section>
      ) : null}
    </div>
  )
}
