import { fireEvent, render, screen, waitFor } from '@testing-library/react'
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
  vi.stubGlobal('fetch', vi.fn()
    .mockResolvedValue(Response.json([booking])))
})

afterEach(() => {
  vi.unstubAllGlobals()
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
    fireEvent.click(screen.getByRole('button', { name: 'Clear filters' }))

    expect(await screen.findByText('KL-12345678')).toBeInTheDocument()
    expect(fetchMock).toHaveBeenLastCalledWith(
      '/api/coordinator/bookings',
      { credentials: 'include' },
    )
  })

  it('opens pickup details and displays the contact, access notes, slot, date and item weights', async () => {
    const fetchMock = vi.mocked(fetch)
    fetchMock.mockResolvedValueOnce(Response.json([booking]))
    fetchMock.mockResolvedValueOnce(Response.json(details))
    render(<CoordinatorBookings apiBaseUrl="" />)

    fireEvent.click(await screen.findByRole('button', { name: 'View details' }))

    expect(await screen.findByText('12 Queen Street, Auckland')).toBeInTheDocument()
    expect(screen.getByText('Call on arrival')).toBeInTheDocument()
    expect(screen.getByText('15 December 2026')).toBeInTheDocument()
    expect(screen.getByText('+64210000000')).toBeInTheDocument()
    expect(screen.getByText('Morning')).toBeInTheDocument()
    expect(screen.getByText('Small — 1.25 kg')).toBeInTheDocument()
    expect(screen.getByText('Medium — 7.5 kg')).toBeInTheDocument()
    expect(fetchMock).toHaveBeenLastCalledWith(
      '/api/coordinator/bookings/booking-1',
      { credentials: 'include' },
    )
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
})
