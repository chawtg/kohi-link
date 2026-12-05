import type { ReactNode } from 'react'

type PageHeaderProps = {
  title: string
  subtitle?: string
  primaryAction?: ReactNode
}

export default function PageHeader({ title, subtitle, primaryAction }: PageHeaderProps) {
  return (
    <header className="ui-page-header">
      <div>
        <h1>{title}</h1>
        {subtitle && <p>{subtitle}</p>}
      </div>
      {primaryAction && <div className="ui-page-header__action">{primaryAction}</div>}
    </header>
  )
}
