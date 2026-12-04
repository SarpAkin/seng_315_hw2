export function Spinner({ label, inline = false }: { label?: string; inline?: boolean }) {
  if (inline) {
    return <span className="spinner spinner-inline" aria-hidden="true" />
  }

  return (
    <div className="spinner-block" role="status" aria-live="polite">
      <span className="spinner" aria-hidden="true" />
      {label ? <span>{label}</span> : null}
    </div>
  )
}
