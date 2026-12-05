import { useState, type FormEvent } from 'react'
import { Navigate } from 'react-router-dom'
import { describeError } from '../api/errors'
import { useSession } from '../auth/SessionContext'
import { Alert } from '../components/Alert'
import { Button } from '../components/Button'
import { TextField } from '../components/Field'
import { Spinner } from '../components/Spinner'
import { MAX_LENGTHS, isValidEmail, validateCustomerFields } from '../utils/validation'

type Mode = 'login' | 'create'

type FaultDetails = ReturnType<typeof describeError>

const demoCustomers = [
  { name: 'Ada Lovelace', email: 'ada.lovelace@example.com', source: 'MariaDB seeder' },
  { name: 'Grace Hopper', email: 'grace.hopper@example.com', source: 'MariaDB seeder' },
  { name: 'Ayse Yilmaz', email: 'ayse.yilmaz@bankconnect.example', source: 'In-memory stubs' },
  { name: 'Mehmet Kaya', email: 'mehmet.kaya@bankconnect.example', source: 'In-memory stubs' },
]

export function LoginPage() {
  const { customer, booting, login, createCustomer } = useSession()
  const [mode, setMode] = useState<Mode>('login')
  const [email, setEmail] = useState('')
  const [password, setPassword] = useState('')
  const [firstName, setFirstName] = useState('')
  const [lastName, setLastName] = useState('')
  const [phoneNumber, setPhoneNumber] = useState('')
  const [error, setError] = useState<FaultDetails | null>(null)
  const [pending, setPending] = useState(false)

  if (booting) {
    return (
      <div className="boot-screen">
        <Spinner label="Restoring your session…" />
      </div>
    )
  }

  if (customer) {
    return <Navigate to="/" replace />
  }

  const switchMode = (nextMode: Mode) => {
    setMode(nextMode)
    setError(null)
  }

  const handleSubmit = async (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault()
    setError(null)

    if (!isValidEmail(email)) {
      setError({ code: 'VALIDATION_ERROR', message: 'Enter a valid email address.' })
      return
    }

    if (mode === 'login') {
      if (!password) {
        setError({ code: 'VALIDATION_ERROR', message: 'Password is required.' })
        return
      }
    } else {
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
    }

    setPending(true)
    try {
      if (mode === 'login') {
        await login(email, password)
      } else {
        await createCustomer({ firstName, lastName, email, phoneNumber })
      }
    } catch (caught) {
      setError(describeError(caught))
    } finally {
      setPending(false)
    }
  }

  return (
    <div className="auth-shell">
      <div className="auth-brand">
        <span className="brand-mark" aria-hidden="true">
          B
        </span>
        <div>
          <p className="eyebrow">SOAP 1.1 demo client</p>
          <h1>BankConnect</h1>
        </div>
      </div>

      <div className="auth-grid">
        <section className="card auth-card" aria-labelledby="auth-heading">
          <div className="mode-switch" role="tablist" aria-label="Authentication mode">
            <button
              type="button"
              role="tab"
              aria-selected={mode === 'login'}
              className={`mode-button ${mode === 'login' ? 'active' : ''}`.trim()}
              onClick={() => switchMode('login')}
            >
              Sign in
            </button>
            <button
              type="button"
              role="tab"
              aria-selected={mode === 'create'}
              className={`mode-button ${mode === 'create' ? 'active' : ''}`.trim()}
              onClick={() => switchMode('create')}
            >
              Create customer
            </button>
          </div>

          <h2 id="auth-heading">{mode === 'login' ? 'Welcome back' : 'Create a customer'}</h2>
          <p className="muted">
            {mode === 'login'
              ? 'Resolve a customer by email to open the demo dashboard.'
              : 'Create a customer, then continue straight to the dashboard.'}
          </p>

          <form className="form" onSubmit={handleSubmit} noValidate>
            {mode === 'create' ? (
              <div className="form-grid">
                <TextField
                  id="firstName"
                  label="First name"
                  value={firstName}
                  onChange={(event) => setFirstName(event.target.value)}
                  maxLength={MAX_LENGTHS.firstName}
                  autoComplete="given-name"
                  required
                />
                <TextField
                  id="lastName"
                  label="Last name"
                  value={lastName}
                  onChange={(event) => setLastName(event.target.value)}
                  maxLength={MAX_LENGTHS.lastName}
                  autoComplete="family-name"
                  required
                />
              </div>
            ) : null}

            <TextField
              id="email"
              label="Email"
              type="email"
              value={email}
              onChange={(event) => setEmail(event.target.value)}
              maxLength={MAX_LENGTHS.email}
              autoComplete="email"
              required
            />

            {mode === 'create' ? (
              <TextField
                id="phoneNumber"
                label="Phone number"
                value={phoneNumber}
                onChange={(event) => setPhoneNumber(event.target.value)}
                maxLength={MAX_LENGTHS.phoneNumber}
                autoComplete="tel"
                placeholder="+905551112233"
                required
              />
            ) : (
              <TextField
                id="password"
                label="Password"
                type="password"
                value={password}
                onChange={(event) => setPassword(event.target.value)}
                autoComplete="current-password"
                hint="Any non-empty password is accepted in this demo."
                required
              />
            )}

            {error ? (
              <Alert tone="error" code={error.code} correlationId={error.correlationId}>
                {error.message}
              </Alert>
            ) : null}

            <Button type="submit" loading={pending} className="btn-block">
              {mode === 'login' ? 'Sign in' : 'Create customer and continue'}
            </Button>
          </form>
        </section>

        <aside className="card demo-card" aria-labelledby="demo-heading">
          <p className="eyebrow">Demo access</p>
          <h2 id="demo-heading">Seeded demo customers</h2>
          <p className="muted">
            MariaDB-seeded accounts are available in the Docker stack (or after running
            <code> BankConnect.Seeder</code>). In-memory stub accounts exist only when the API runs
            with <code>Data__UseInMemoryStubs=true</code>. Choose any entry and use any non-empty
            password.
          </p>

          <ul className="demo-list">
            {demoCustomers.map((demoCustomer) => (
              <li key={demoCustomer.email}>
                <div>
                  <strong>{demoCustomer.name}</strong>
                  <span className="demo-email">{demoCustomer.email}</span>
                  <span className="demo-email">{demoCustomer.source}</span>
                </div>
                <Button
                  variant="secondary"
                  className="btn-small"
                  onClick={() => {
                    setMode('login')
                    setEmail(demoCustomer.email)
                    setPassword('demo')
                    setError(null)
                  }}
                >
                  Use
                </Button>
              </li>
            ))}
          </ul>

          <p className="notice">
            Demo login is not real authentication: credentials are never verified, no token is
            issued, and the rest of the API is unauthenticated.
          </p>
        </aside>
      </div>
    </div>
  )
}
