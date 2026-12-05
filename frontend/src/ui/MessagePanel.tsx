import type { ReactNode } from 'react'

type MessagePanelProps = {
  illustration: ReactNode
  children: ReactNode
}

// A centred illustration with a message and next action, for no-access and not-found pages.
export default function MessagePanel({ illustration, children }: MessagePanelProps) {
  return (
    <div className="ui-message-panel">
      {illustration}
      {children}
    </div>
  )
}
