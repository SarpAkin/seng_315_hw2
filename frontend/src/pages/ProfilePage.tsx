import { useState, type FormEvent } from 'react'
import { describeError } from '../api/errors'
import { useSession } from '../auth/SessionContext'
import { Alert } from '../components/Alert'
import { Button } from '../components/Button'
import { CopyButton } from '../components/CopyButton'
import { TextField } from '../components/Field'
import { formatDate } from '../utils/format'
import { MAX_LENGTHS, validateCustomerFields } from '../utils/validation'

type FaultDetails = ReturnType<typeof describeError>

export function ProfilePage() {
  const { customer, updateCustomer } = useSession()
  const [firstName, setFirstName] = useState(customer?.firstName ?? '')
  const [lastName, setLastName] = useState(customer?.lastName ?? '')
  const [email, setEmail] = useState(customer?.email ?? '')
  const [phoneNumber, setPhoneNumber] = useState(customer?.phoneNumber ?? '')
  const [error, setError] = useState<FaultDetails | null>(null)
  const [success, setSuccess] = useState<string | null>(null)
  const [pending, setPending] = useState(false)

  if (!customer) {
    return null
  }

  const handleSubmit = async (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault()
    setError(null)
    setSuccess(null)

    const validationMessage = validateCustomerFields({
      firstName,
      lastName,
      email,
      phoneNumber,
    })

    if (validationMessage) {
      setError({ code: 'VALIDATION_ERROR', message: validationMessage })
      return
    }

    setPending(true)
    try {
      const updated = await updateCustomer({
        customerId: customer.customerId,
        firstName,
        lastName,
        email,
        phoneNumber,
      })
      setFirstName(updated.firstName)
      setLastName(updated.lastName)
      setEmail(updated.email)
      setPhoneNumber(updated.phoneNumber)
      setSuccess('Profile updated.')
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
          <p className="eyebrow">Profile</p>
          <h1>Your details</h1>
          <p className="muted">Update the customer record via the SOAP UpdateCustomer operation.</p>
        </div>
      </header>

      <section className="card">
        <div className="profile-meta">
          <div>
            <span className="eyebrow">Customer ID</span>
            <div className="table-id">
              <code>{customer.customerId}</code>
              <CopyButton value={customer.customerId} label="Copy" />
            </div>
          </div>
          <div>
            <span className="eyebrow">Created</span>
            <span>{formatDate(customer.createdAt)}</span>
          </div>
          <div>
            <span className="eyebrow">Last updated</span>
            <span>{formatDate(customer.updatedAt)}</span>
          </div>
        </div>

        <form className="form" onSubmit={handleSubmit} noValidate>
          <div className="form-grid">
            <TextField
              id="profileFirstName"
              label="First name"
              value={firstName}
              onChange={(event) => setFirstName(event.target.value)}
              maxLength={MAX_LENGTHS.firstName}
              autoComplete="given-name"
              required
            />
            <TextField
              id="profileLastName"
              label="Last name"
              value={lastName}
              onChange={(event) => setLastName(event.target.value)}
              maxLength={MAX_LENGTHS.lastName}
              autoComplete="family-name"
              required
            />
          </div>

          <TextField
            id="profileEmail"
            label="Email"
            type="email"
            value={email}
            onChange={(event) => setEmail(event.target.value)}
            maxLength={MAX_LENGTHS.email}
            autoComplete="email"
            required
          />

          <TextField
            id="profilePhoneNumber"
            label="Phone number"
            value={phoneNumber}
            onChange={(event) => setPhoneNumber(event.target.value)}
            maxLength={MAX_LENGTHS.phoneNumber}
            autoComplete="tel"
            required
          />

          {success ? <Alert tone="success">{success}</Alert> : null}
          {error ? (
            <Alert tone="error" code={error.code} correlationId={error.correlationId}>
              {error.message}
            </Alert>
          ) : null}

          <Button type="submit" loading={pending}>
            Save changes
          </Button>
        </form>
      </section>
    </div>
  )
}
