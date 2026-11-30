import { fireEvent, render, screen, waitFor } from '@testing-library/react'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import CustomerBookingForm from './CustomerBookingForm'

beforeEach(() => {
  vi.stubGlobal('fetch', vi.fn())
})

afterEach(() => {
  vi.unstubAllGlobals()
})

function fillBookingDetails() {
  fireEvent.change(screen.getByLabelText('Pickup address'), {
    target: { value: '12 Queen Street, Auckland' },
  })
  fireEvent.change(screen.getByLabelText('Pickup date'), {
    target: { value: '2099-12-30' },
  })
  fireEvent.change(screen.getByLabelText('Pickup slot'), { target: { value: 'Morning' } })
  fireEvent.change(screen.getByLabelText('Contact number'), { target: { value: '+64210000000' } })
  fireEvent.click(screen.getByRole('button', { name: 'Add item' }))
  fireEvent.change(screen.getByLabelText('Size preset'), { target: { value: 'Small' } })
}

describe('CustomerBookingForm', () => {
  it('submits a valid pickup and displays the booking reference', async () => {
    vi.mocked(fetch).mockResolvedValueOnce(Response.json(
      { reference: 'KL-12345678', status: 'Requested' },
      { status: 201 },
    ))
    render(<CustomerBookingForm apiBaseUrl="" />)
    expect(screen.getByRole('link', { name: 'openrouteservice' })).toHaveAttribute(
      'href',
      'https://openrouteservice.org/',
    )
    expect(screen.getByRole('link', { name: 'OpenStreetMap contributors' })).toHaveAttribute(
      'href',
      'https://www.openstreetmap.org/copyright',
    )
    fillBookingDetails()
    fireEvent.change(screen.getByLabelText('Weight (kg)'), { target: { value: '30' } })
    fireEvent.submit(screen.getByRole('form', { name: 'Book a pickup' }))

    expect(await screen.findByRole('status')).toHaveTextContent('Booking reference: KL-12345678')
    expect(fetch).toHaveBeenCalledWith(
      '/api/bookings',
      expect.objectContaining({
        method: 'POST',
        credentials: 'include',
        body: expect.stringContaining('"weightKg":30'),
      }),
    )
  })

  it('rejects weights above 30 kg before submitting', () => {
    render(<CustomerBookingForm apiBaseUrl="" />)
    fillBookingDetails()
    fireEvent.change(screen.getByLabelText('Weight (kg)'), { target: { value: '30.1' } })
    fireEvent.submit(screen.getByRole('form', { name: 'Book a pickup' }))

    expect(screen.getByText('Maximum weight per item is 30 kg')).toBeInTheDocument()
    expect(fetch).not.toHaveBeenCalled()
  })

  it('requires a slot and at least one item', () => {
    render(<CustomerBookingForm apiBaseUrl="" />)
    fireEvent.change(screen.getByLabelText('Pickup address'), {
      target: { value: '12 Queen Street, Auckland' },
    })
    fireEvent.change(screen.getByLabelText('Pickup date'), {
      target: { value: '2099-12-30' },
    })
    fireEvent.change(screen.getByLabelText('Contact number'), { target: { value: '0210000000' } })
    fireEvent.submit(screen.getByRole('form', { name: 'Book a pickup' }))

    expect(screen.getByText('Choose morning or afternoon', { selector: 'p' })).toBeInTheDocument()
    expect(screen.getByText('A booking must include 1 to 20 items.')).toBeInTheDocument()
    expect(fetch).not.toHaveBeenCalled()
  })

  it('prevents adding a 21st item and states the booking limit', () => {
    render(<CustomerBookingForm apiBaseUrl="" />)

    for (let count = 0; count < 20; count++) {
      fireEvent.click(screen.getByRole('button', { name: 'Add item' }))
    }

    expect(screen.getByRole('button', { name: 'Add item' })).toBeDisabled()
    expect(screen.getByText('A booking must include 1 to 20 items.')).toBeInTheDocument()
    expect(screen.getAllByRole('group', { name: /^Item \d+$/ })).toHaveLength(20)
  })

  it('shows an address lookup error returned by the API', async () => {
    vi.mocked(fetch).mockResolvedValueOnce(Response.json(
      { errors: { address: ['Pickups are only available in Auckland.'] } },
      { status: 400 },
    ))
    render(<CustomerBookingForm apiBaseUrl="" />)
    fillBookingDetails()
    fireEvent.change(screen.getByLabelText('Weight (kg)'), { target: { value: '1' } })
    fireEvent.submit(screen.getByRole('form', { name: 'Book a pickup' }))

    await waitFor(() =>
      expect(screen.getByText('Pickups are only available in Auckland.')).toBeInTheDocument())
  })
})
