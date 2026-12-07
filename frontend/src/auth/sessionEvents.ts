type SessionExpiredListener = () => void

const listeners = new Set<SessionExpiredListener>()

/**
 * Subscribes to session-expired notifications raised when the API rejects the stored token.
 * Returns an unsubscribe function.
 */
export function subscribeToSessionExpired(listener: SessionExpiredListener): () => void {
  listeners.add(listener)

  return () => {
    listeners.delete(listener)
  }
}

export function notifySessionExpired(): void {
  for (const listener of listeners) {
    listener()
  }
}
