import type { ReactNode } from 'react'
import { SuccessCheckIllustration } from './Illustrations'

type SuccessNoticeProps = {
  children: ReactNode
}

export default function SuccessNotice({ children }: SuccessNoticeProps) {
  return (
    <div className="ui-success-notice">
      <SuccessCheckIllustration className="ui-success-notice__illustration" />
      <p className="form-success" role="status">{children}</p>
    </div>
  )
}
