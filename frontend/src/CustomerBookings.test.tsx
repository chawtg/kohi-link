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
        canCancel: true,
        cancellationUnavailableMessage: null,
        canReschedule: true,
        reschedulingUnavailableMessage: null,
      },
      {
        reference: 'KL-MIDDLE',
        pickupDate: '2026-12-09',
        slot: 'Morning',
        status: 'Collected',
        canCancel: false,
        cancellationUnavailableMessage: 'This booking cannot be cancelled.',
        canReschedule: false,
        reschedulingUnavailableMessage: 'This booking cannot be rescheduled.',
      },
      {
        reference: 'KL-OLDEST',
        pickupDate: '2026-12-08',
        slot: 'Afternoon',
        status: 'Requested',
        canCancel: true,
        cancellationUnavailableMessage: null,
        canReschedule: true,
        reschedulingUnavailableMessage: null,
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
        canCancel: true,
        cancellationUnavailableMessage: null,
        canReschedule: true,
        reschedulingUnavailableMessage: null,
      }]))
      .mockResolvedValueOnce(Response.json([{
        reference: 'KL-12345678',
        pickupDate: '2026-12-10',
        slot: 'Morning',
        status: 'Collected',
        canCancel: false,
        cancellationUnavailableMessage: 'This booking cannot be cancelled.',
        canReschedule: false,
        reschedulingUnavailableMessage: 'This booking cannot be rescheduled.',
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

  it('cancels a booking after confirmation and updates its status', async () => {
    vi.stubGlobal('confirm', vi.fn(() => true))
    vi.mocked(fetch)
      .mockResolvedValueOnce(Response.json([{
        reference: 'KL-12345678',
        pickupDate: '2026-12-10',
        slot: 'Morning',
        status: 'Assigned',
        canCancel: true,
        cancellationUnavailableMessage: null,
        canReschedule: true,
        reschedulingUnavailableMessage: null,
      }]))
      .mockResolvedValueOnce(Response.json({ status: 'Cancelled' }))

    render(<CustomerBookings apiBaseUrl="" />)

    fireEvent.click(await screen.findByRole('button', { name: 'Cancel' }))

    expect(await screen.findByText('Cancelled')).toBeInTheDocument()
    expect(screen.getByText('This booking is already cancelled.')).toBeInTheDocument()
    expect(confirm).toHaveBeenCalledWith('Cancel pickup KL-12345678?')
    expect(fetch).toHaveBeenLastCalledWith('/api/bookings/KL-12345678/cancel', {
      method: 'POST',
      credentials: 'include',
    })
  })

  it('does not send a cancellation request when confirmation is declined', async () => {
    vi.stubGlobal('confirm', vi.fn(() => false))
    vi.mocked(fetch).mockResolvedValueOnce(Response.json([{
      reference: 'KL-12345678',
      pickupDate: '2026-12-10',
      slot: 'Morning',
      status: 'Assigned',
      canCancel: true,
      cancellationUnavailableMessage: null,
      canReschedule: true,
      reschedulingUnavailableMessage: null,
    }]))

    render(<CustomerBookings apiBaseUrl="" />)

    fireEvent.click(await screen.findByRole('button', { name: 'Cancel' }))

    expect(screen.getByText('Assigned')).toBeInTheDocument()
    expect(fetch).toHaveBeenCalledTimes(1)
  })

  it('shows the coordinator guidance instead of a cancel action when ineligible', async () => {
    vi.mocked(fetch).mockResolvedValueOnce(Response.json([{
      reference: 'KL-12345678',
      pickupDate: '2026-12-10',
      slot: 'Morning',
      status: 'Failed',
      canCancel: false,
      cancellationUnavailableMessage:
        'Failed bookings cannot be cancelled. You can reschedule this booking or contact the coordinator.',
      canReschedule: true,
      reschedulingUnavailableMessage: null,
    }]))

    render(<CustomerBookings apiBaseUrl="" />)

    expect(await screen.findByText(/Failed bookings cannot be cancelled/)).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Cancel' })).not.toBeInTheDocument()
  })

  it('reschedules a booking to the selected date and slot', async () => {
    vi.mocked(fetch)
      .mockResolvedValueOnce(Response.json([{
        reference: 'KL-12345678',
        pickupDate: '2026-12-10',
        slot: 'Morning',
        status: 'Assigned',
        canCancel: true,
        cancellationUnavailableMessage: null,
        canReschedule: true,
        reschedulingUnavailableMessage: null,
      }]))
      .mockResolvedValueOnce(Response.json({ status: 'Rescheduled' }))

    render(<CustomerBookings apiBaseUrl="" />)

    fireEvent.click(await screen.findByRole('button', { name: 'Reschedule' }))
    fireEvent.change(screen.getByLabelText('New pickup date'), {
      target: { value: '2026-12-12' },
    })
    fireEvent.change(screen.getByLabelText('New time slot'), {
      target: { value: 'Afternoon' },
    })
    fireEvent.click(screen.getByRole('button', { name: 'Confirm reschedule' }))

    expect(await screen.findByText('Rescheduled')).toBeInTheDocument()
    expect(screen.getByText('12 Dec 2026')).toBeInTheDocument()
    expect(screen.getByText('Afternoon')).toBeInTheDocument()
    expect(fetch).toHaveBeenLastCalledWith('/api/bookings/KL-12345678/reschedule', {
      method: 'POST',
      credentials: 'include',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({ pickupDate: '2026-12-12', slot: 'Afternoon' }),
    })
  })

  it('shows the coordinator guidance instead of a reschedule action after the cutoff', async () => {
    vi.mocked(fetch).mockResolvedValueOnce(Response.json([{
      reference: 'KL-12345678',
      pickupDate: '2026-12-10',
      slot: 'Morning',
      status: 'Assigned',
      canCancel: false,
      cancellationUnavailableMessage: 'The 48-hour cancellation window has passed.',
      canReschedule: false,
      reschedulingUnavailableMessage:
        'The 48-hour rescheduling window has passed. Please contact the coordinator.',
    }]))

    render(<CustomerBookings apiBaseUrl="" />)

    expect(await screen.findByText(/Please contact the coordinator/)).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Reschedule' })).not.toBeInTheDocument()
  })
})
