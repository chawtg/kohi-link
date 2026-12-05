import { fireEvent, render, screen, waitFor, within } from '@testing-library/react'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import CoordinatorBookings from './CoordinatorBookings'

const booking = {
  id: 'booking-1',
  reference: 'KL-12345678',
  suburb: 'Mount Eden',
  pickupDate: '2026-12-15',
  slot: 'Morning',
  status: 'Requested',
}

const details = {
  ...booking,
  address: '12 Queen Street, Auckland',
  accessNotes: 'Call on arrival',
  contactNumber: '+64210000000',
  items: [
    { sizePreset: 'Small', weightKg: 1.25 },
    { sizePreset: 'Medium', weightKg: 7.5 },
  ],
}

beforeEach(() => {
  window.history.replaceState(null, '', '/coordinator/requests')
  vi.stubGlobal('fetch', vi.fn()
    .mockResolvedValue(Response.json([booking])))
})

afterEach(() => {
  vi.unstubAllGlobals()
  window.history.replaceState(null, '', '/')
})

describe('CoordinatorBookings', () => {
  it('filters pickup requests and clears a filter with one click when there are no matches', async () => {
    const fetchMock = vi.mocked(fetch)
    fetchMock.mockResolvedValueOnce(Response.json([booking]))
    fetchMock.mockResolvedValueOnce(Response.json([]))
    fetchMock.mockResolvedValueOnce(Response.json([booking]))
    render(<CoordinatorBookings apiBaseUrl="" />)

    await screen.findByText('KL-12345678')
    fireEvent.change(screen.getByLabelText('Status'), { target: { value: 'Requested' } })
    fireEvent.change(screen.getByLabelText('Pickup date'), {
      target: { value: '2026-12-15' },
    })
    fireEvent.change(screen.getByLabelText('Area (suburb)'), {
      target: { value: 'Mount Eden' },
    })
    fireEvent.submit(screen.getByRole('form', { name: 'Filter pickup requests' }))

    expect(await screen.findByText('No pickups found')).toBeInTheDocument()
    expect(fetchMock).toHaveBeenNthCalledWith(
      2,
      '/api/coordinator/bookings?status=Requested&pickupDate=2026-12-15&area=Mount+Eden',
      { credentials: 'include' },
    )
    expect(window.location.search).toBe('?status=Requested&pickupDate=2026-12-15&area=Mount+Eden')
    fireEvent.click(screen.getByRole('button', { name: 'Clear filters' }))

    expect(await screen.findByText('KL-12345678')).toBeInTheDocument()
    expect(fetchMock).toHaveBeenLastCalledWith(
      '/api/coordinator/bookings',
      { credentials: 'include' },
    )
    expect(window.location.search).toBe('')
  })

  it('restores request filters from the page URL', async () => {
    window.history.replaceState(
      null,
      '',
      '/coordinator/requests?status=Requested&pickupDate=2026-12-15&area=Mount+Eden',
    )
    render(<CoordinatorBookings apiBaseUrl="" />)

    expect(await screen.findByText('KL-12345678')).toBeInTheDocument()
    expect(screen.getByLabelText('Status')).toHaveValue('Requested')
    expect(screen.getByLabelText('Pickup date')).toHaveValue('2026-12-15')
    expect(screen.getByLabelText('Area (suburb)')).toHaveValue('Mount Eden')
    expect(fetch).toHaveBeenCalledWith(
      '/api/coordinator/bookings?status=Requested&pickupDate=2026-12-15&area=Mount+Eden',
      { credentials: 'include' },
    )
  })

  it('restores request filters when browser history changes the URL', async () => {
    render(<CoordinatorBookings apiBaseUrl="" />)
    await screen.findByText('KL-12345678')

    window.history.pushState(null, '', '/coordinator/requests?status=Failed')
    fireEvent(window, new PopStateEvent('popstate'))

    await waitFor(() => {
      expect(screen.getByLabelText('Status')).toHaveValue('Failed')
      expect(fetch).toHaveBeenLastCalledWith(
        '/api/coordinator/bookings?status=Failed',
        { credentials: 'include' },
      )
    })
  })

  it('opens pickup details and displays the contact, access notes, slot, date and item weights', async () => {
    const fetchMock = vi.mocked(fetch)
    fetchMock.mockResolvedValueOnce(Response.json([booking]))
    fetchMock.mockResolvedValueOnce(Response.json(details))
    render(<CoordinatorBookings apiBaseUrl="" />)

    fireEvent.click(await screen.findByRole('button', { name: 'View details' }))

    expect(await screen.findByText('12 Queen Street, Auckland')).toBeInTheDocument()
    expect(window.location.search).toBe('?bookingId=booking-1')
    // The list stays visible beside the panel, so read the details from the panel
    const panel = screen.getByRole('complementary')
    expect(within(panel).getByText('Call on arrival')).toBeInTheDocument()
    expect(within(panel).getByText('15 December 2026')).toBeInTheDocument()
    expect(within(panel).getByText('+64210000000')).toBeInTheDocument()
    expect(within(panel).getByText('Morning')).toBeInTheDocument()
    expect(within(panel).getByText('Small — 1.25 kg')).toBeInTheDocument()
    expect(within(panel).getByText('Medium — 7.5 kg')).toBeInTheDocument()
    expect(fetchMock).toHaveBeenLastCalledWith(
      '/api/coordinator/bookings/booking-1',
      { credentials: 'include' },
    )
  })

  it('shows immutable status history in chronological order with each actor and timestamp', async () => {
    const history = [
      {
        id: 'history-1',
        fromStatus: 'Requested',
        toStatus: 'Scheduled',
        changedBy: 'Coordinator One',
        changedAt: '2026-12-01T21:00:00Z',
        note: null,
      },
      {
        id: 'history-2',
        fromStatus: 'Scheduled',
        toStatus: 'Assigned',
        changedBy: 'Coordinator One',
        changedAt: '2026-12-01T21:01:00Z',
        note: null,
      },
      {
        id: 'history-3',
        fromStatus: 'Assigned',
        toStatus: 'En route',
        changedBy: 'Driver One',
        changedAt: '2026-12-01T21:02:00Z',
        note: null,
      },
      {
        id: 'history-4',
        fromStatus: 'En route',
        toStatus: 'Collected',
        changedBy: 'Driver One',
        changedAt: '2026-12-01T21:03:00Z',
        note: null,
      },
    ]
    const fetchMock = vi.mocked(fetch)
    fetchMock.mockResolvedValueOnce(Response.json([booking]))
    fetchMock.mockResolvedValueOnce(Response.json(details))
    fetchMock.mockResolvedValueOnce(Response.json(history))
    render(<CoordinatorBookings apiBaseUrl="" />)

    fireEvent.click(await screen.findByRole('button', { name: 'View details' }))
    await screen.findByText('12 Queen Street, Auckland')
    fireEvent.click(screen.getByRole('button', { name: 'View status history' }))
    expect(window.location.search).toBe('?bookingId=booking-1&history=1')

    const statusHistory = await screen.findByRole('list', { name: 'Status history' })
    expect(Array.from(statusHistory.querySelectorAll('li')).map(
      (entry) => entry.querySelector('strong')?.textContent,
    )).toEqual([
      'Requested → Scheduled',
      'Scheduled → Assigned',
      'Assigned → En route',
      'En route → Collected',
    ])
    expect(statusHistory).toHaveTextContent('Coordinator One')
    expect(statusHistory).toHaveTextContent('Driver One')
    expect(statusHistory).toHaveTextContent('2 Dec 2026')
    expect(statusHistory).toHaveTextContent('10:00 am')
    expect(fetchMock).toHaveBeenLastCalledWith(
      '/api/coordinator/bookings/booking-1/history',
      { credentials: 'include' },
    )
    expect(screen.queryByRole('button', { name: /edit|delete/i })).not.toBeInTheDocument()
  })

  it('shows a failed pickup reason in the list and details', async () => {
    const failedBooking = {
      ...booking,
      status: 'Failed',
      failureReason: 'Customer not available',
    }
    const failedDetails = {
      ...details,
      ...failedBooking,
      failureNote: null,
    }
    const fetchMock = vi.mocked(fetch)
    fetchMock.mockResolvedValueOnce(Response.json([failedBooking]))
    fetchMock.mockResolvedValueOnce(Response.json(failedDetails))
    render(<CoordinatorBookings apiBaseUrl="" />)

    expect(await screen.findByText('Failure reason: Customer not available')).toBeInTheDocument()
    fireEvent.click(screen.getByRole('button', { name: 'View details' }))

    expect(await screen.findByText('Customer not available')).toBeInTheDocument()
  })

  it('accepts a Requested pickup and refreshes the requests', async () => {
    const fetchMock = vi.mocked(fetch)
    fetchMock.mockResolvedValueOnce(Response.json([booking]))
    fetchMock.mockResolvedValueOnce(Response.json({ status: 'Scheduled' }))
    fetchMock.mockResolvedValueOnce(Response.json([]))
    render(<CoordinatorBookings apiBaseUrl="" />)

    fireEvent.click(await screen.findByRole('button', { name: 'Accept pickup' }))

    expect(await screen.findByText('Pickup accepted and scheduled.')).toBeInTheDocument()
    expect(fetchMock).toHaveBeenNthCalledWith(
      2,
      '/api/coordinator/bookings/booking-1/accept',
      { method: 'POST', credentials: 'include' },
    )
    await waitFor(() => expect(screen.queryByText('KL-12345678')).not.toBeInTheDocument())
  })

  it('sorts the table by a column and keeps the list visible beside the panel', async () => {
    const other = { ...booking, id: 'booking-2', reference: 'KL-00000001', suburb: 'Grey Lynn' }
    const fetchMock = vi.mocked(fetch)
    fetchMock.mockResolvedValueOnce(Response.json([booking, other]))
    fetchMock.mockResolvedValueOnce(Response.json({ ...details, status: 'Scheduled' }))
    render(<CoordinatorBookings apiBaseUrl="" />)

    await screen.findByText('KL-12345678')
    const references = () => screen.getAllByRole('row').slice(1)
      .map((row) => within(row).getAllByRole('cell')[0].textContent)
    expect(references()).toEqual(['KL-12345678', 'KL-00000001'])
    fireEvent.click(screen.getByRole('button', { name: 'Reference' }))
    expect(references()).toEqual(['KL-00000001', 'KL-12345678'])
    expect(screen.getByRole('columnheader', { name: 'Reference' }))
      .toHaveAttribute('aria-sort', 'ascending')

    fireEvent.click(screen.getAllByRole('button', { name: 'View details' })[0])
    const panel = await screen.findByRole('complementary')
    expect(await within(panel).findByText('12 Queen Street, Auckland')).toBeInTheDocument()
    expect(references()).toHaveLength(2)
    expect(within(panel).getByRole('link', { name: 'Assign to a route' }))
      .toHaveAttribute('href', '/coordinator/routes?date=2026-12-15&tab=changes')
  })
})
