import type { ReactNode } from 'react'

// Simple geometric spot illustrations. Inline SVG, decorative only, painted with
// design tokens through the .ui-illustration__* classes (no colours in the markup).

type IllustrationProps = {
  className?: string
}

function Illustration({ className, children }: IllustrationProps & { children: ReactNode }) {
  return (
    <svg
      aria-hidden="true"
      className={className ? `ui-illustration ${className}` : 'ui-illustration'}
      focusable="false"
      viewBox="0 0 96 96"
    >
      {children}
    </svg>
  )
}

export function ParcelIllustration({ className }: IllustrationProps) {
  return (
    <Illustration className={className}>
      <ellipse className="ui-illustration__shadow" cx="48" cy="82" rx="30" ry="5" />
      <path className="ui-illustration__tint ui-illustration__line" d="M18 36 48 24l30 12v34L48 82 18 70Z" />
      <path className="ui-illustration__line" d="M18 36 48 48l30-12M48 48v34" />
      <path className="ui-illustration__accent" d="m33 30 30 12v10l-8-3v-8L33 40Z" />
    </Illustration>
  )
}

export function VanIllustration({ className }: IllustrationProps) {
  return (
    <Illustration className={className}>
      <ellipse className="ui-illustration__shadow" cx="48" cy="82" rx="36" ry="5" />
      <rect className="ui-illustration__tint ui-illustration__line" x="10" y="30" width="46" height="40" rx="5" />
      <path className="ui-illustration__solid" d="M56 40h14l12 14v16H56Z" />
      <path className="ui-illustration__surface" d="M62 45h6l7 9H62Z" />
      <rect className="ui-illustration__accent" x="20" y="42" width="26" height="8" rx="2" />
      <circle className="ui-illustration__surface ui-illustration__line" cx="30" cy="72" r="8" />
      <circle className="ui-illustration__surface ui-illustration__line" cx="70" cy="72" r="8" />
    </Illustration>
  )
}

export function MapPinRouteIllustration({ className }: IllustrationProps) {
  return (
    <Illustration className={className}>
      <path
        className="ui-illustration__route"
        d="M16 80c16 0 14-16 30-16s16 16 34 16"
      />
      <circle className="ui-illustration__surface ui-illustration__line" cx="16" cy="80" r="5" />
      <circle className="ui-illustration__surface ui-illustration__line" cx="80" cy="80" r="5" />
      <path
        className="ui-illustration__solid"
        d="M48 12c-12 0-20 9-20 20 0 15 20 32 20 32s20-17 20-32c0-11-8-20-20-20Z"
      />
      <circle className="ui-illustration__surface" cx="48" cy="32" r="8" />
      <circle className="ui-illustration__accent" cx="48" cy="32" r="3" />
    </Illustration>
  )
}

export function SuccessCheckIllustration({ className }: IllustrationProps) {
  return (
    <Illustration className={className}>
      <circle className="ui-illustration__tint" cx="48" cy="48" r="34" />
      <circle className="ui-illustration__solid" cx="48" cy="48" r="24" />
      <path className="ui-illustration__check" d="m37 49 8 8 15-17" />
      <circle className="ui-illustration__accent" cx="20" cy="26" r="4" />
      <circle className="ui-illustration__accent" cx="78" cy="68" r="3" />
    </Illustration>
  )
}
