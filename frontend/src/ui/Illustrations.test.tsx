import { render, screen } from '@testing-library/react'
import { describe, expect, it } from 'vitest'
import EmptyState from './EmptyState'
import {
  MapPinRouteIllustration,
  ParcelIllustration,
  SuccessCheckIllustration,
  VanIllustration,
} from './Illustrations'
import MessagePanel from './MessagePanel'
import SkeletonRows from './SkeletonRows'
import SuccessNotice from './SuccessNotice'

const illustrations = {
  parcel: ParcelIllustration,
  van: VanIllustration,
  'map pin with route': MapPinRouteIllustration,
  'success check': SuccessCheckIllustration,
}

describe('illustrations', () => {
  it.each(Object.entries(illustrations))(
    '%s is decorative, small and loads nothing external',
    (_name, Illustration) => {
      const { container } = render(<Illustration />)
      const svg = container.querySelector('svg')!
      expect(svg).toHaveAttribute('aria-hidden', 'true')
      expect(svg.outerHTML.length).toBeLessThan(5000)
      expect(svg.outerHTML).not.toMatch(/https?:|href=|#[0-9a-f]{3,8}\b|style=/i)
    },
  )

  it('EmptyState shows the parcel by default and keeps its message readable', () => {
    const { container } = render(<EmptyState message="No bookings yet." />)
    expect(screen.getByText('No bookings yet.')).toBeInTheDocument()
    expect(container.querySelector('[aria-hidden="true"] svg')).not.toBeNull()
  })

  it('MessagePanel keeps its message and action outside the hidden illustration', () => {
    render(
      <MessagePanel illustration={<MapPinRouteIllustration />}>
        <p role="alert">You don't have access to this page.</p>
      </MessagePanel>,
    )
    expect(screen.getByRole('alert')).toHaveTextContent("You don't have access")
  })

  it('SuccessNotice announces the message as a status', () => {
    render(<SuccessNotice>Pickup requested.</SuccessNotice>)
    expect(screen.getByRole('status')).toHaveTextContent('Pickup requested.')
  })

  it('SkeletonRows exposes one loading status and hides the bars', () => {
    const { container } = render(<SkeletonRows label="Loading bookings…" rows={3} />)
    expect(screen.getByRole('status', { name: 'Loading bookings…' })).toBeInTheDocument()
    expect(container.querySelectorAll('.ui-skeleton[aria-hidden="true"]')).toHaveLength(3)
  })
})
