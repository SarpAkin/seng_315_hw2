import { useEffect, useState, type FormEvent } from 'react'
import { Link, useSearchParams } from 'react-router-dom'
import { getAccountsByCustomer, getBalance } from '../api/accountService'
import { describeError } from '../api/errors'
import { transferMoney } from '../api/transferService'
import type { Account, Balance, TransferResult } from '../api/types'
import { useSession } from '../auth/SessionContext'
import { Alert } from '../components/Alert'
import { Button } from '../components/Button'
import { CopyButton } from '../components/CopyButton'
import { SelectField, TextAreaField, TextField } from '../components/Field'
import { Spinner } from '../components/Spinner'
import { StatusBadge } from '../components/StatusBadge'
import { TransferStatusTracker } from '../components/TransferStatusTracker'
import { createId } from '../utils/idempotency'
import { formatIban, formatMoney } from '../utils/format'
import {
  MAX_LENGTHS,
  isPositiveAmount,
  isValidIban,
  normalizeCurrency,
  normalizeIban,
  validateTransferFields,
} from '../utils/validation'

type FaultDetails = ReturnType<typeof describeError>

export function TransferPage() {
  const { customer } = useSession()
  const [searchParams] = useSearchParams()
  const preselectedIban = searchParams.get('from')

  const [accounts, setAccounts] = useState<Account[]>([])
  const [loadingAccounts, setLoadingAccounts] = useState(true)
  const [accountsError, setAccountsError] = useState<FaultDetails | null>(null)
  const [fromIban, setFromIban] = useState('')
  const [toIban, setToIban] = useState('')
  const [amount, setAmount] = useState('')
  const [description, setDescription] = useState('')
  const [idempotencyKey, setIdempotencyKey] = useState(() => createId())
  const [destination, setDestination] = useState<Balance | null>(null)
  const [destinationError, setDestinationError] = useState<FaultDetails | null>(null)
  const [checkingDestination, setCheckingDestination] = useState(false)
  const [error, setError] = useState<FaultDetails | null>(null)
  const [pending, setPending] = useState(false)
  const [result, setResult] = useState<TransferResult | null>(null)

  useEffect(() => {
    if (!customer) {
      return
    }

    let cancelled = false
    setLoadingAccounts(true)
    setAccountsError(null)

    getAccountsByCustomer(customer.customerId)
      .then((nextAccounts) => {
        if (cancelled) {
          return
        }

        setAccounts(nextAccounts)

        const activeAccounts = nextAccounts.filter(
          (account) => account.status.toUpperCase() === 'ACTIVE',
        )
        const preferred = activeAccounts.find(
          (account) => normalizeIban(account.iban) === normalizeIban(preselectedIban ?? ''),
        )

        setFromIban((current) => current || preferred?.iban || activeAccounts[0]?.iban || '')
      })
      .catch((caught: unknown) => {
        if (!cancelled) {
          setAccountsError(describeError(caught))
        }
      })
      .finally(() => {
        if (!cancelled) {
          setLoadingAccounts(false)
        }
      })

    return () => {
      cancelled = true
    }
  }, [customer, preselectedIban])

  const activeAccounts = accounts.filter((account) => account.status.toUpperCase() === 'ACTIVE')
  const sourceAccount = activeAccounts.find(
    (account) => normalizeIban(account.iban) === normalizeIban(fromIban),
  )
  const sourceCurrency = sourceAccount?.currency ?? ''

  const destinationCurrencyMismatch =
    Boolean(destination && sourceCurrency) &&
    normalizeCurrency(destination?.currency ?? '') !== normalizeCurrency(sourceCurrency)
  const destinationNotActive = Boolean(destination) && destination?.status.toUpperCase() !== 'ACTIVE'

  const lookupDestination = async () => {
    const normalized = normalizeIban(toIban)

    if (!normalized) {
      setDestination(null)
      setDestinationError(null)
      return
    }

    if (!isValidIban(normalized)) {
      setDestination(null)
      setDestinationError({ code: 'VALIDATION_ERROR', message: 'Enter a valid destination IBAN.' })
      return
    }

    if (sourceAccount && normalized === normalizeIban(sourceAccount.iban)) {
      setDestination(null)
      setDestinationError({
        code: 'VALIDATION_ERROR',
        message: 'Source and destination IBANs must be different.',
      })
      return
    }

    setCheckingDestination(true)
    setDestinationError(null)

    try {
      setDestination(await getBalance(normalized))
    } catch (caught) {
      setDestination(null)
      setDestinationError(describeError(caught))
    } finally {
      setCheckingDestination(false)
    }
  }

  const handleSubmit = async (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault()
    setError(null)

    if (!sourceAccount) {
      setError({ code: 'VALIDATION_ERROR', message: 'Select a source account.' })
      return
    }

    const parsedAmount = Number(amount)

    if (!isPositiveAmount(parsedAmount)) {
      setError({ code: 'INVALID_AMOUNT', message: 'Transfer amount must be greater than zero.' })
      return
    }

    const validationMessage = validateTransferFields({
      fromIban,
      toIban,
      amount: parsedAmount,
      description,
    })

    if (validationMessage) {
      setError({ code: 'VALIDATION_ERROR', message: validationMessage })
      return
    }

    let resolvedDestination = destination

    if (!resolvedDestination || normalizeIban(resolvedDestination.iban) !== normalizeIban(toIban)) {
      setCheckingDestination(true)
      setDestinationError(null)

      try {
        resolvedDestination = await getBalance(normalizeIban(toIban))
        setDestination(resolvedDestination)
      } catch (caught) {
        setDestinationError(describeError(caught))
        return
      } finally {
        setCheckingDestination(false)
      }
    }

    if (!resolvedDestination) {
      setError({ code: 'VALIDATION_ERROR', message: 'Destination account could not be verified.' })
      return
    }

    if (
      normalizeCurrency(resolvedDestination.currency) !== normalizeCurrency(sourceCurrency)
    ) {
      setError({
        code: 'VALIDATION_ERROR',
        message: `Destination uses ${resolvedDestination.currency}, but the source account uses ${sourceCurrency}. Choose a matching account.`,
      })
      return
    }

    if (resolvedDestination.status.toUpperCase() !== 'ACTIVE') {
      setError({
        code: 'VALIDATION_ERROR',
        message: `Destination account status is ${resolvedDestination.status}. Only ACTIVE accounts can receive funds.`,
      })
      return
    }

    setPending(true)
    try {
      const nextResult = await transferMoney({
        idempotencyKey,
        fromIban,
        toIban,
        amount: parsedAmount,
        currency: sourceCurrency,
        description: description.trim() || undefined,
      })
      setResult(nextResult)
    } catch (caught) {
      setError(describeError(caught))
    } finally {
      setPending(false)
    }
  }

  const startNewTransfer = () => {
    setResult(null)
    setIdempotencyKey(createId())
    setToIban('')
    setAmount('')
    setDescription('')
    setDestination(null)
    setDestinationError(null)
    setError(null)
  }

  if (loadingAccounts) {
    return (
      <div className="page page-narrow">
        <Spinner label="Loading your accounts…" />
      </div>
    )
  }

  if (accountsError) {
    return (
      <div className="page page-narrow">
        <Alert tone="error" code={accountsError.code} correlationId={accountsError.correlationId}>
          {accountsError.message}
        </Alert>
      </div>
    )
  }

  if (activeAccounts.length === 0) {
    return (
      <div className="page page-narrow">
        <section className="card empty-state">
          <h1>Transfer money</h1>
          <p className="muted">You need an ACTIVE account before you can send a transfer.</p>
          <Link className="btn btn-primary" to="/accounts/open">
            Open an account
          </Link>
        </section>
      </div>
    )
  }

  return (
    <div className="page page-narrow">
      <header className="page-header">
        <div>
          <p className="eyebrow">Transfers</p>
          <h1>Send money</h1>
          <p className="muted">Create a PENDING transfer. Settlement happens asynchronously.</p>
        </div>
        <Link className="btn btn-ghost" to="/">
          Back to dashboard
        </Link>
      </header>

      {result ? (
        <section className="card">
          <p className="eyebrow">Transfer accepted</p>
          <h2>Transaction created</h2>
          <div className="tracker-meta">
            <code>{result.transactionId}</code>
            <CopyButton value={result.transactionId} label="Copy ID" />
          </div>
          <TransferStatusTracker
            transactionId={result.transactionId}
            initialStatus={result.status}
          />
          <div className="button-row">
            <Button onClick={startNewTransfer}>Start another transfer</Button>
            <Link className="btn btn-secondary" to="/transactions">
              View transactions
            </Link>
          </div>
        </section>
      ) : (
        <section className="card">
          <form className="form" onSubmit={handleSubmit} noValidate>
            <SelectField
              id="fromIban"
              label="Source account"
              value={fromIban}
              onChange={(event) => {
                setFromIban(event.target.value)
                setDestination(null)
                setDestinationError(null)
              }}
              hint="Only ACTIVE accounts can send transfers."
            >
              {activeAccounts.map((account) => (
                <option key={account.accountId} value={account.iban}>
                  {account.currency} · {formatIban(account.iban)} ·{' '}
                  {formatMoney(account.balance, account.currency)}
                </option>
              ))}
            </SelectField>

            <TextField
              id="sourceCurrency"
              label="Currency"
              value={sourceCurrency}
              readOnly
              hint="Derived from the selected source account."
            />

            <TextField
              id="toIban"
              label="Destination IBAN"
              value={toIban}
              onChange={(event) => {
                setToIban(event.target.value)
                setDestination(null)
                setDestinationError(null)
              }}
              onBlur={() => void lookupDestination()}
              placeholder="TR33 0006 1005 1978 6457 8413 28"
              hint="The recipient account is checked when this field loses focus."
              required
            />

            {checkingDestination ? <Spinner label="Checking destination…" /> : null}

            {destination ? (
              <div className="destination-card" aria-live="polite">
                <div>
                  <span className="eyebrow">Recipient</span>
                  <strong>{destination.currency}</strong>
                </div>
                <StatusBadge status={destination.status} />
              </div>
            ) : null}

            {destinationError ? (
              <Alert tone="error" code={destinationError.code} correlationId={destinationError.correlationId}>
                {destinationError.message}
              </Alert>
            ) : null}

            {destinationCurrencyMismatch ? (
              <Alert tone="warning">
                Currency mismatch: destination is {destination?.currency}, source is {sourceCurrency}. The
                transfer is blocked until they match.
              </Alert>
            ) : null}

            {destinationNotActive ? (
              <Alert tone="warning">
                Destination account status is {destination?.status}; only ACTIVE accounts can receive
                funds.
              </Alert>
            ) : null}

            <TextField
              id="amount"
              label="Amount"
              type="number"
              min="0.01"
              step="0.01"
              inputMode="decimal"
              value={amount}
              onChange={(event) => setAmount(event.target.value)}
              hint={`Sends in ${sourceCurrency}.`}
              required
            />

            <TextAreaField
              id="description"
              label="Description"
              value={description}
              onChange={(event) => setDescription(event.target.value)}
              maxLength={MAX_LENGTHS.description}
              hint={`Optional, up to ${MAX_LENGTHS.description} characters.`}
              rows={3}
            />

            {error ? (
              <Alert tone="error" code={error.code} correlationId={error.correlationId}>
                {error.message}
              </Alert>
            ) : null}

            <Button
              type="submit"
              loading={pending}
              disabled={destinationCurrencyMismatch || destinationNotActive}
            >
              Send transfer
            </Button>
          </form>
        </section>
      )}
    </div>
  )
}
