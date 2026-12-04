import { useCallback, useEffect, useState } from 'react'
import { getTransferStatus } from '../api/transferService'
import { describeError } from '../api/errors'
import { formatDate } from '../utils/format'
import { Alert } from './Alert'
import { Button } from './Button'
import { CopyButton } from './CopyButton'
import { StatusBadge } from './StatusBadge'

const POLL_INTERVAL_MS = 2_000
const POLL_WINDOW_MS = 30_000

interface TransferStatusTrackerProps {
  transactionId: string
  initialStatus?: string
}

type FaultDetails = ReturnType<typeof describeError>

export function TransferStatusTracker({
  transactionId,
  initialStatus = 'PENDING',
}: TransferStatusTrackerProps) {
  const [status, setStatus] = useState(initialStatus)
  const [failureReason, setFailureReason] = useState<string | undefined>(undefined)
  const [updatedAt, setUpdatedAt] = useState<string | undefined>(undefined)
  const [error, setError] = useState<FaultDetails | null>(null)
  const [refreshing, setRefreshing] = useState(false)
  const [polling, setPolling] = useState(false)
  const [timedOut, setTimedOut] = useState(false)

  useEffect(() => {
    let cancelled = false
    let timer: number | undefined
    const deadline = Date.now() + POLL_WINDOW_MS

    setStatus(initialStatus)
    setFailureReason(undefined)
    setUpdatedAt(undefined)
    setError(null)
    setTimedOut(false)
    setPolling(true)

    const tick = async () => {
      if (cancelled) {
        return
      }

      try {
        const next = await getTransferStatus(transactionId)
        if (cancelled) {
          return
        }

        setStatus(next.status)
        setFailureReason(next.failureReason)
        setUpdatedAt(next.updatedAt)
        setError(null)

        if (next.status === 'COMPLETED' || next.status === 'FAILED') {
          setPolling(false)
          return
        }
      } catch (caught) {
        if (cancelled) {
          return
        }

        setError(describeError(caught))
      }

      if (Date.now() >= deadline) {
        setTimedOut(true)
        setPolling(false)
        return
      }

      timer = window.setTimeout(tick, POLL_INTERVAL_MS)
    }

    timer = window.setTimeout(tick, POLL_INTERVAL_MS)

    return () => {
      cancelled = true
      if (timer !== undefined) {
        window.clearTimeout(timer)
      }
    }
  }, [transactionId, initialStatus])

  const handleRefresh = useCallback(async () => {
    setRefreshing(true)
    try {
      const next = await getTransferStatus(transactionId)
      setStatus(next.status)
      setFailureReason(next.failureReason)
      setUpdatedAt(next.updatedAt)
      setError(null)

      if (next.status === 'COMPLETED' || next.status === 'FAILED') {
        setPolling(false)
      }
    } catch (caught) {
      setError(describeError(caught))
    } finally {
      setRefreshing(false)
    }
  }, [transactionId])

  return (
    <div className="tracker">
      <div className="tracker-header">
        <div>
          <p className="eyebrow">Transfer status</p>
          <div className="tracker-status" aria-live="polite">
            <StatusBadge status={status} />
            {polling ? <span className="tracker-polling">Polling every 2s…</span> : null}
          </div>
        </div>
        <Button variant="secondary" className="btn-small" onClick={handleRefresh} loading={refreshing}>
          Refresh status
        </Button>
      </div>

      <div className="tracker-meta">
        <span>
          Transaction ID: <code>{transactionId}</code>
        </span>
        <CopyButton value={transactionId} label="Copy ID" />
      </div>

      {updatedAt ? <p className="muted">Last updated {formatDate(updatedAt)}</p> : null}
      {failureReason ? <p className="failure-reason">Failure reason: {failureReason}</p> : null}
      {timedOut ? (
        <p className="muted">Status polling stopped after 30 seconds. Use “Refresh status” to check again.</p>
      ) : null}
      {error ? (
        <Alert tone="error" code={error.code} correlationId={error.correlationId}>
          {error.message}
        </Alert>
      ) : null}

      <p className="notice">
        Transfers are processed asynchronously. In demo stub mode they stay PENDING because the
        background consumer is disabled.
      </p>
    </div>
  )
}
