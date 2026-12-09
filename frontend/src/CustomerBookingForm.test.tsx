import { fireEvent, render, screen, waitFor } from '@testing-library/react'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import CustomerBookingForm from './CustomerBookingForm'

const bookingOptions = {
  minItemWeightKg: 0.1,
  maxItemWeightKg: 30,
  sizePresets: [
    { name: 'Small', maxLengthCm: 30, maxWidthCm: 20, maxHeightCm: 15 },
    { name: 'Medium', maxLengthCm: 40, maxWidthCm: 30, maxHeightCm: 25 },
    { name: 'Large', maxLengthCm: 60, maxWidthCm: 40, maxHeightCm: 40 },
    { name: 'ExtraLarge', maxLengthCm: 70, maxWidthCm: 45, maxHeightCm: 45 },
  ],
}

beforeEach(() => {
  vi.stubGlobal('fetch', vi.fn((input: RequestInfo | URL) => {
    const url = String(input)
    if (url.endsWith('/api/bookings/config')) {
      return Promise.resolve(Response.json(bookingOptions))
    }
    if (url.endsWith('/api/bookings/address-suggestions')) {
      return Promise.resolve(Response.json({ suggestions: [] }))
    }
    if (url.endsWith('/api/bookings/address-validation')) {
      return Promise.resolve(Response.json({ status: 'found' }))
    }
    return Promise.resolve(Response.json({ reference: 'KL-12345678' }, { status: 201 }))
  }))
})

afterEach(() => {
  vi.unstubAllGlobals()
})

async function fillBookingDetails() {
  fireEvent.click(screen.getByRole('button', { name: 'Add item' }))
  await screen.findByRole('option', { name: 'Small — 30 × 20 × 15 cm' })
  fireEvent.change(screen.getByLabelText('Pickup address'), {
    target: { value: '12 Queen Street, Auckland' },
  })
  fireEvent.change(screen.getByLabelText('Pickup date'), {
    target: { value: '2099-12-30' },
  })
  fireEvent.change(screen.getByLabelText('Pickup slot'), { target: { value: 'Morning' } })
  fireEvent.change(screen.getByLabelText('Contact number'), { target: { value: '+64210000000' } })
  fireEvent.change(screen.getByLabelText('Size preset'), { target: { value: 'Small' } })
}

function expectBookingNotSubmitted() {
  expect(fetch).not.toHaveBeenCalledWith('/api/bookings', expect.anything())
}

describe('CustomerBookingForm', () => {
  it('submits a valid pickup and displays the booking reference', async () => {
    render(<CustomerBookingForm apiBaseUrl="" />)
    expect(screen.getByRole('link', { name: 'openrouteservice' })).toHaveAttribute(
      'href',
      'https://openrouteservice.org/',
    )
    expect(screen.getByRole('link', { name: 'OpenStreetMap contributors' })).toHaveAttribute(
      'href',
      'https://www.openstreetmap.org/copyright',
    )
    await fillBookingDetails()
    fireEvent.change(screen.getByLabelText('Weight (kg)'), { target: { value: '30' } })
    fireEvent.submit(screen.getByRole('form', { name: 'Book a pickup' }))

    await waitFor(() => expect(screen.getByRole('status'))
      .toHaveTextContent('Pickup requested. Booking reference: KL-12345678'))
    expect(fetch).toHaveBeenCalledWith(
      '/api/bookings',
      expect.objectContaining({
        method: 'POST',
        credentials: 'include',
        body: expect.stringContaining('"weightKg":30'),
      }),
    )
  })

  it('shows preset dimensions from booking configuration', async () => {
    render(<CustomerBookingForm apiBaseUrl="" />)

    fireEvent.click(screen.getByRole('button', { name: 'Add item' }))
    expect(await screen.findByRole('option', { name: 'Extra Large — 70 × 45 × 45 cm' }))
      .toBeInTheDocument()
    expect(screen.getByRole('combobox', { name: 'Size preset' })).toBeInstanceOf(
      HTMLSelectElement,
    )
    expect(screen.getByText('Maximum 30 kg per item')).toBeInTheDocument()
  })

  it('rejects weights above 30 kg before submitting', async () => {
    render(<CustomerBookingForm apiBaseUrl="" />)
    await fillBookingDetails()
    fireEvent.change(screen.getByLabelText('Weight (kg)'), { target: { value: '30.1' } })
    expect(screen.getByText('Weight cannot be more than 30 kg per item.')).toBeInTheDocument()
    fireEvent.submit(screen.getByRole('form', { name: 'Book a pickup' }))

    expectBookingNotSubmitted()
  })

  it('rejects zero weight before submitting', async () => {
    render(<CustomerBookingForm apiBaseUrl="" />)
    await fillBookingDetails()
    fireEvent.change(screen.getByLabelText('Weight (kg)'), { target: { value: '0' } })
    fireEvent.submit(screen.getByRole('form', { name: 'Book a pickup' }))

    expect(screen.getByText('Enter an item weight from 0.1 to 30 kg.')).toBeInTheDocument()
    expectBookingNotSubmitted()
  })

  it('requires a slot and at least one item', async () => {
    render(<CustomerBookingForm apiBaseUrl="" />)
    fireEvent.click(screen.getByRole('button', { name: 'Add item' }))
    await screen.findByRole('option', { name: 'Small — 30 × 20 × 15 cm' })
    fireEvent.click(screen.getByRole('button', { name: 'Remove item' }))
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
    expectBookingNotSubmitted()
  })

  it('prevents adding a 21st item and states the booking limit', async () => {
    render(<CustomerBookingForm apiBaseUrl="" />)
    fireEvent.click(screen.getByRole('button', { name: 'Add item' }))
    await screen.findByRole('option', { name: 'Small — 30 × 20 × 15 cm' })

    for (let count = 0; count < 19; count++) {
      fireEvent.click(screen.getByRole('button', { name: 'Add item' }))
    }

    expect(screen.getByRole('button', { name: 'Add item' })).toBeDisabled()
    expect(screen.getByText('A booking must include 1 to 20 items.')).toBeInTheDocument()
    expect(screen.getAllByRole('group', { name: /^Item \d+$/ })).toHaveLength(20)
  })

  it('shows an address lookup error returned by the API', async () => {
    vi.mocked(fetch).mockImplementation((input: RequestInfo | URL) => {
      const url = String(input)
      if (url.endsWith('/api/bookings/config')) return Promise.resolve(Response.json(bookingOptions))
      if (url.endsWith('/api/bookings/address-validation')) {
        return Promise.resolve(Response.json({ status: 'outsideServiceArea' }))
      }
      return Promise.resolve(Response.json(
        { errors: { address: ['We currently only collect within Auckland.'] } },
        { status: 400 },
      ))
    })
    render(<CustomerBookingForm apiBaseUrl="" />)
    await fillBookingDetails()
    fireEvent.change(screen.getByLabelText('Weight (kg)'), { target: { value: '1' } })
    fireEvent.submit(screen.getByRole('form', { name: 'Book a pickup' }))

    await waitFor(() =>
      expect(screen.getByText('We currently only collect within Auckland.')).toBeInTheDocument())
    expectBookingNotSubmitted()
  })

  it('shows Auckland-only suggestions while typing and selects one without an error', async () => {
    vi.mocked(fetch).mockImplementation((input: RequestInfo | URL) => {
      const url = String(input)
      if (url.endsWith('/api/bookings/config')) return Promise.resolve(Response.json(bookingOptions))
      if (url.endsWith('/api/bookings/address-suggestions')) {
        return Promise.resolve(Response.json({
          suggestions: ['14 Queen Street, Warkworth, Auckland Region, New Zealand'],
        }))
      }
      if (url.endsWith('/api/bookings/address-validation')) {
        return Promise.resolve(Response.json({ status: 'found' }))
      }
      return Promise.resolve(Response.json({ reference: 'KL-12345678' }, { status: 201 }))
    })
    render(<CustomerBookingForm apiBaseUrl="" />)
    const addressField = screen.getByLabelText('Pickup address')
    fireEvent.focus(addressField)
    fireEvent.change(addressField, { target: { value: '14 Queen Street, Warkworth' } })

    const suggestion = await screen.findByRole('option', {
      name: '14 Queen Street, Warkworth, Auckland Region, New Zealand',
    })
    fireEvent.click(suggestion)

    expect(addressField).toHaveValue('14 Queen Street, Warkworth, Auckland Region, New Zealand')
    expect(screen.queryByText('We currently only collect within Auckland.')).not.toBeInTheDocument()
    expect(fetch).not.toHaveBeenCalledWith(
      '/api/bookings/address-validation',
      expect.anything(),
    )
  })

  it('shows a clear message when the address cannot be found', async () => {
    vi.mocked(fetch).mockImplementation((input: RequestInfo | URL) => {
      const url = String(input)
      if (url.endsWith('/api/bookings/config')) return Promise.resolve(Response.json(bookingOptions))
      if (url.endsWith('/api/bookings/address-validation')) {
        return Promise.resolve(Response.json({ status: 'notFound' }))
      }
      return Promise.resolve(Response.json({ reference: 'KL-12345678' }, { status: 201 }))
    })
    render(<CustomerBookingForm apiBaseUrl="" />)
    await fillBookingDetails()
    fireEvent.change(screen.getByLabelText('Weight (kg)'), { target: { value: '1' } })
    fireEvent.submit(screen.getByRole('form', { name: 'Book a pickup' }))

    expect(await screen.findByText(
      "We couldn't find that address. Check it or choose a suggestion.",
    )).toBeInTheDocument()
    expectBookingNotSubmitted()
  })

  it('shows unavailable suggestions with a retry action', async () => {
    vi.mocked(fetch).mockImplementation((input: RequestInfo | URL) => {
      const url = String(input)
      if (url.endsWith('/api/bookings/config')) return Promise.resolve(Response.json(bookingOptions))
      if (url.endsWith('/api/bookings/address-suggestions')) {
        return Promise.resolve(Response.json(
          { title: 'Address lookup unavailable' },
          { status: 503 },
        ))
      }
      if (url.endsWith('/api/bookings/address-validation')) {
        return Promise.resolve(Response.json({ status: 'found' }))
      }
      return Promise.resolve(Response.json({ reference: 'KL-12345678' }, { status: 201 }))
    })
    render(<CustomerBookingForm apiBaseUrl="" />)
    const addressField = screen.getByLabelText('Pickup address')
    fireEvent.focus(addressField)
    fireEvent.change(addressField, { target: { value: '12 Queen Street' } })

    expect(await screen.findByText(/Address suggestions are unavailable/)).toBeInTheDocument()
    const retryButton = screen.getByRole('button', { name: 'Retry suggestions' })
    fireEvent.click(retryButton)
    await waitFor(() => expect(fetch).toHaveBeenCalledTimes(3))
  })

  it('does not submit an unchecked address when lookup is unavailable', async () => {
    vi.mocked(fetch).mockImplementation((input: RequestInfo | URL) => {
      const url = String(input)
      if (url.endsWith('/api/bookings/config')) return Promise.resolve(Response.json(bookingOptions))
      if (url.endsWith('/api/bookings/address-validation')) {
        return Promise.resolve(Response.json(
          { title: 'Address lookup unavailable' },
          { status: 503 },
        ))
      }
      return Promise.resolve(Response.json({ reference: 'KL-12345678' }, { status: 201 }))
    })
    render(<CustomerBookingForm apiBaseUrl="" />)
    await fillBookingDetails()
    fireEvent.change(screen.getByLabelText('Weight (kg)'), { target: { value: '1' } })
    fireEvent.submit(screen.getByRole('form', { name: 'Book a pickup' }))

    expect(await screen.findByText(
      'Address lookup is unavailable. Retry the address check before booking.',
    )).toBeInTheDocument()
    expectBookingNotSubmitted()
  })
})
