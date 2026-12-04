import { formatMoney } from '../utils/format'

export function Money({
  amount,
  currency,
  className = '',
}: {
  amount: number
  currency: string
  className?: string
}) {
  return <span className={`money ${className}`.trim()}>{formatMoney(amount, currency)}</span>
}
