// KohiLink logo mark: a route line joining two stops, inside a rounded tile.
export default function BrandMark({ className }: { className?: string }) {
  return (
    <svg
      aria-hidden="true"
      className={className ? `brand-mark ${className}` : 'brand-mark'}
      focusable="false"
      viewBox="0 0 40 40"
    >
      <rect className="brand-mark__tile" x="0" y="0" width="40" height="40" rx="10" />
      <path className="brand-mark__line" d="M11 28c0-9 7-5 9-9s4-5 9-7" />
      <circle className="brand-mark__node" cx="11" cy="28" r="3.5" />
      <circle className="brand-mark__node brand-mark__node--end" cx="29" cy="12" r="3.5" />
    </svg>
  )
}
