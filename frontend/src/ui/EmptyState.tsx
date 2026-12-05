import type { ReactNode } from 'react'
import { ParcelIllustration } from './Illustrations'

type EmptyStateProps = {
  message: string
  illustration?: ReactNode
  nextAction?: ReactNode
}

export default function EmptyState({ message, illustration, nextAction }: EmptyStateProps) {
  return (
    <div className="ui-empty-state">
      <span aria-hidden="true" className="ui-empty-state__illustration">
        {illustration ?? <ParcelIllustration />}
      </span>
      <p>{message}</p>
      {nextAction && <div>{nextAction}</div>}
    </div>
  )
}
