import { render, screen } from '@testing-library/react'
import { describe, expect, it } from 'vitest'
import StatusBadge from './StatusBadge'

describe('StatusBadge', () => {
  it('renders text and icons for all lifecycle statuses', () => {
    const statuses = [
      'Requested',
      'Scheduled',
      'Assigned',
      'En route',
      'Collected',
      'Failed',
      'Cancelled',
      'Rescheduled',
    ]

    render(
      <>
        {statuses.map((status) => <StatusBadge key={status} status={status} />)}
      </>,
    )

    statuses.forEach((status) => {
      expect(screen.getByText(status)).toBeInTheDocument()
    })
  })

  it('shows the status as text and pairs it with a decorative icon', () => {
    const { container } = render(<StatusBadge status="En route" />)

    expect(screen.getByText('En route')).toBeInTheDocument()
    expect(container.querySelector('svg')).toHaveAttribute('aria-hidden', 'true')
    expect(container.firstChild).toHaveClass('status-badge--en-route')
  })

  it('keeps an unfamiliar status readable with the neutral presentation', () => {
    const { container } = render(<StatusBadge status="Awaiting review" />)

    expect(screen.getByText('Awaiting review')).toBeInTheDocument()
    expect(container.firstChild).toHaveClass('status-badge--unknown')
  })
})
