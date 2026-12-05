import type { ReactNode } from 'react'
import Card from './Card'

type StatCardProps = {
  icon: ReactNode
  number: string | number
  label: string
}

export default function StatCard({ icon, number, label }: StatCardProps) {
  return (
    <Card className="ui-stat-card">
      <span aria-hidden="true" className="ui-stat-card__icon">{icon}</span>
      <strong className="ui-stat-card__number">{number}</strong>
      <span className="ui-stat-card__label">{label}</span>
    </Card>
  )
}
