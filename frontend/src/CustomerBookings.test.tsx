import { fireEvent, render, screen, within } from '@testing-library/react'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import CustomerBookings from './CustomerBookings'

beforeEach(() => {
  vi.stubGlobal('fetch', vi.fn())
})

afterEach(() => {
  vi.unstubAllGlobals()
})

describe('CustomerBookings', () => {
  it('shows exactly the customer bookings with the newest first', async () => {
    vi.mocked(fetch).mockResolvedValueOnce(Response.json([
      {
        reference: 'KL-NEWEST',
        pickupDate: '2026-12-10',
        slot: 'Afternoon',
        status: 'Assigned',
      },
      {
        reference: 'KL-MIDDLE',
        pickupDate: '2026-12-09',
        slot: 'Morning',
        status: 'Collected',
      },
      {
        reference: 'KL-OLDEST',
        pickupDate: '2026-12-08',
        slot: 'Afternoon',
        status: 'Requested',
      },
    ]))

    render(<CustomerBookings apiBaseUrl="" />)

    const table = await screen.findByRole('table', { name: 'My bookings' })
    const rows = within(table).getAllByRole('row')

    expect(rows).toHaveLength(4)
    expect(rows[0]).toHaveTextContent('Reference')
    expect(rows[0]).toHaveTextContent('Pickup date')
    expect(rows[0]).toHaveTextContent('Time slot')
    expect(rows[0]).toHaveTextContent('Status')
    expect(rows.slice(1).map((row) => within(row).getAllByRole('cell')[0].textContent)).toEqual([
      'KL-NEWEST',
      'KL-MIDDLE',
      'KL-OLDEST',
    ])
    expect(rows[1]).toHaveTextContent('10 Dec 2026')
    expect(rows[1]).toHaveTextContent('Afternoon')
    expect(rows[1]).toHaveTextContent('Assigned')
    expect(fetch).toHaveBeenCalledWith('/api/bookings', { credentials: 'include' })
  })

  it('shows the latest status after refreshing the list', async () => {
    vi.mocked(fetch)
      .mockResolvedValueOnce(Response.json([{
        reference: 'KL-12345678',
        pickupDate: '2026-12-10',
        slot: 'Morning',
        status: 'Assigned',
      }]))
      .mockResolvedValueOnce(Response.json([{
        reference: 'KL-12345678',
        pickupDate: '2026-12-10',
        slot: 'Morning',
        status: 'Collected',
      }]))

    render(<CustomerBookings apiBaseUrl="" />)

    expect(await screen.findByText('Assigned')).toBeInTheDocument()
    fireEvent.click(screen.getByRole('button', { name: 'Refresh' }))

    expect(await screen.findByText('Collected')).toBeInTheDocument()
    expect(screen.queryByText('Assigned')).not.toBeInTheDocument()
    expect(fetch).toHaveBeenCalledTimes(2)
  })

  it('shows an empty state with a link to the pickup form', async () => {
    vi.mocked(fetch).mockResolvedValueOnce(Response.json([]))

    render(<CustomerBookings apiBaseUrl="" />)

    expect(await screen.findByText('No bookings yet.')).toBeInTheDocument()
    expect(screen.getByRole('link', { name: 'Book a pickup' })).toHaveAttribute(
      'href',
      '#book-a-pickup',
    )
  })
})
