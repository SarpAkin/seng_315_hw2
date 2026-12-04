import type { ReactNode } from 'react'

export type AlertTone = 'info' | 'success' | 'warning' | 'error'

interface AlertProps {
  tone?: AlertTone
  code?: string
  correlationId?: string
  onDismiss?: () => void
  children: ReactNode
}

export function Alert({ tone = 'info', code, correlationId, onDismiss, children }: AlertProps) {
  return (
    <div
      className={`alert alert-${tone}`}
      role={tone === 'error' ? 'alert' : 'status'}
      aria-live="polite"
    >
      <div className="alert-body">
        <div className="alert-message">{children}</div>
        {code ? <div className="alert-meta">Error code: <code>{code}</code></div> : null}
        {correlationId ? (
          <div className="alert-meta">
            Correlation ID: <code>{correlationId}</code>
          </div>
        ) : null}
      </div>
      {onDismiss ? (
        <button type="button" className="alert-dismiss" onClick={onDismiss} aria-label="Dismiss">
          ×
        </button>
      ) : null}
    </div>
  )
}
