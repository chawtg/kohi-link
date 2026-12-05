import type { ReactNode } from 'react'

export type RouteTimelineItem = {
  id: string
  label: ReactNode
  number?: number
  active?: boolean
  complete?: boolean
}

type RouteTimelineProps = {
  items: readonly RouteTimelineItem[]
  label?: string
}

export default function RouteTimeline({ items, label = 'Route stops' }: RouteTimelineProps) {
  return (
    <ol aria-label={label} className="ui-route-timeline">
      {items.map((item) => (
        <li
          className={[
            'ui-route-timeline__item',
            item.complete ? 'ui-route-timeline__item--complete' : '',
            item.active ? 'ui-route-timeline__item--active' : '',
          ].filter(Boolean).join(' ')}
          key={item.id}
        >
          <span aria-hidden="true" className="ui-route-timeline__node">
            {item.complete ? (
              <svg
                fill="none"
                stroke="currentColor"
                strokeLinecap="round"
                strokeLinejoin="round"
                strokeWidth="2.5"
                viewBox="0 0 24 24"
              >
                <path d="m5 12 4 4L19 6" />
              </svg>
            ) : item.number}
          </span>
          <div>{item.label}</div>
        </li>
      ))}
    </ol>
  )
}
