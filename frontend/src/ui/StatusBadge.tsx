import type { ReactNode } from 'react'

type StatusPresentation = {
  tone: string
  icon: ReactNode
}

const presentations: Record<string, StatusPresentation> = {
  Requested: {
    tone: 'requested',
    icon: <circle cx="12" cy="12" r="7" />,
  },
  Scheduled: {
    tone: 'scheduled',
    icon: (
      <>
        <rect x="4" y="6" width="16" height="14" rx="2" />
        <path d="M8 3v5M16 3v5M4 10h16" />
      </>
    ),
  },
  Assigned: {
    tone: 'assigned',
    icon: (
      <>
        <circle cx="12" cy="8" r="3" />
        <path d="M5 20a7 7 0 0 1 14 0" />
      </>
    ),
  },
  'En route': {
    tone: 'en-route',
    icon: (
      <>
        <circle cx="6" cy="18" r="2" />
        <circle cx="18" cy="6" r="2" />
        <path d="M8 18c6 0 2-10 8-10" />
      </>
    ),
  },
  Collected: {
    tone: 'collected',
    icon: <path d="m5 12 4 4L19 6" />,
  },
  Failed: {
    tone: 'failed',
    icon: (
      <>
        <path d="M12 4 21 20H3L12 4Z" />
        <path d="M12 10v4M12 17h.01" />
      </>
    ),
  },
  Cancelled: {
    tone: 'cancelled',
    icon: <path d="m6 6 12 12M18 6 6 18" />,
  },
  Rescheduled: {
    tone: 'rescheduled',
    icon: (
      <>
        <circle cx="12" cy="12" r="8" />
        <path d="M12 7v5l3 2" />
      </>
    ),
  },
  unknown: {
    tone: 'unknown',
    icon: <circle cx="12" cy="12" r="7" />,
  },
}

type StatusBadgeProps = {
  status: string
  as?: 'span' | 'dt'
  role?: 'status'
}

function StatusIcon({ icon }: { icon: ReactNode }) {
  return (
    <svg
      aria-hidden="true"
      className="status-badge__icon"
      fill="none"
      stroke="currentColor"
      strokeLinecap="round"
      strokeLinejoin="round"
      strokeWidth="2"
      viewBox="0 0 24 24"
    >
      {icon}
    </svg>
  )
}

export default function StatusBadge({ status, as = 'span', role }: StatusBadgeProps) {
  const presentation = presentations[status] ?? presentations.unknown
  const className = `status-badge status-badge--${presentation.tone}`

  if (as === 'dt') {
    return (
      <dt className={className}>
        <StatusIcon icon={presentation.icon} />
        {status}
      </dt>
    )
  }

  return (
    <span aria-live={role === 'status' ? 'polite' : undefined} className={className} role={role}>
      <StatusIcon icon={presentation.icon} />
      {status}
    </span>
  )
}
