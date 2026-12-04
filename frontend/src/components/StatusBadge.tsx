export function StatusBadge({ status }: { status: string }) {
  const normalized = status.trim().toUpperCase() || 'UNKNOWN'
  return <span className={`badge badge-${normalized.toLowerCase()}`}>{normalized}</span>
}
