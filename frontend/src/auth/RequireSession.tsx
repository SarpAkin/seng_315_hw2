import type { ReactNode } from 'react'
import { Navigate } from 'react-router-dom'
import { useSession } from './SessionContext'
import { Button } from '../components/Button'
import { Spinner } from '../components/Spinner'

export function RequireSession({ children }: { children: ReactNode }) {
  const { customer, booting, bootError, retryBootstrap, logout } = useSession()

  if (booting) {
    return (
      <div className="boot-screen">
        <Spinner label="Restoring your session…" />
      </div>
    )
  }

  if (bootError) {
    return (
      <div className="boot-screen">
        <div className="card boot-card">
          <p className="eyebrow">Connection problem</p>
          <h1>Cannot reach BankConnect</h1>
          <p role="alert">{bootError}</p>
          <div className="button-row">
            <Button onClick={retryBootstrap}>Retry</Button>
            <Button variant="secondary" onClick={logout}>
              Sign out
            </Button>
          </div>
        </div>
      </div>
    )
  }

  if (!customer) {
    return <Navigate to="/login" replace />
  }

  return <>{children}</>
}
