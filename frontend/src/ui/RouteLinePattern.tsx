type RouteLinePatternProps = {
  className?: string
  opacity?: number
}

export default function RouteLinePattern({ className, opacity = 0.2 }: RouteLinePatternProps) {
  return (
    <svg
      aria-hidden="true"
      className={className}
      fill="none"
      stroke="currentColor"
      strokeLinecap="round"
      strokeLinejoin="round"
      viewBox="0 0 240 120"
      style={{ opacity }}
    >
      <path d="M20 92c46 0 35-64 82-64 38 0 27 64 118 64" />
      <circle cx="20" cy="92" r="6" />
      <circle cx="102" cy="28" r="6" />
      <circle cx="220" cy="92" r="6" />
    </svg>
  )
}
