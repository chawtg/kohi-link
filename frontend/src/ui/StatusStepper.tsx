import StatusBadge from './StatusBadge'

type StatusStepperProps = {
  currentStatus: 'Requested' | 'Scheduled' | 'Assigned' | 'En route' | 'Collected'
}

const statuses = ['Requested', 'Scheduled', 'Assigned', 'En route', 'Collected'] as const

export default function StatusStepper({ currentStatus }: StatusStepperProps) {
  const currentIndex = statuses.indexOf(currentStatus)
  return (
    <ol aria-label="Pickup status" className="ui-status-stepper">
      {statuses.map((status, index) => (
        <li
          aria-current={index === currentIndex ? 'step' : undefined}
          className={index <= currentIndex ? 'ui-status-stepper__item--current' : ''}
          key={status}
        >
          <StatusBadge status={status} />
        </li>
      ))}
    </ol>
  )
}
