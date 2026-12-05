type ProgressBarProps = {
  value: number
  max: number
  label: string
  tone?: 'brand' | 'danger'
}

export default function ProgressBar({ value, max, label, tone = 'brand' }: ProgressBarProps) {
  const safeMax = max > 0 ? max : 1
  const clamped = Math.min(Math.max(value, 0), safeMax)
  const percent = Math.round((clamped / safeMax) * 100)

  return (
    <div
      aria-label={label}
      aria-valuemax={safeMax}
      aria-valuemin={0}
      aria-valuenow={clamped}
      className={`ui-progress ui-progress--${tone}`}
      role="progressbar"
    >
      <span className="ui-progress__fill" style={{ width: `${percent}%` }} />
    </div>
  )
}
