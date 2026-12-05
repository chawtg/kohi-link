import { fireEvent, render, screen, within } from '@testing-library/react'
import { afterEach, describe, expect, it, vi } from 'vitest'
import DriverRoute from './DriverRoute'

afterEach(() => {
  vi.unstubAllGlobals()
})

describe('DriverRoute', () => {
  it('shows only the stop selected by its detail route', async () => {
    vi.stubGlobal('fetch', vi.fn().mockResolvedValue(Response.json({
      driverName: 'Sam Driver',
      pickupDate: '2026-12-15',
      vehicleRegistration: 'ABC123',
      stops: [
        {
          bookingId: 'booking-1',
          reference: 'KL-00000001',
          address: '1 Queen Street',
          suburb: 'Auckland Central',
          slot: 'Morning',
          accessNotes: null,
          status: 'Assigned',
          arrivedAt: null,
          failureReason: null,
          failureNote: null,
          items: [{ sizePreset: 'Small', weightKg: 2 }],
        },
        {
          bookingId: 'booking-2',
          reference: 'KL-00000002',
          address: '2 Queen Street',
          suburb: 'Auckland Central',
          slot: 'Afternoon',
          accessNotes: null,
          status: 'Assigned',
          arrivedAt: null,
          failureReason: null,
          failureNote: null,
          items: [],
        },
      ],
    })))
    render(<DriverRoute apiBaseUrl="" stopId="booking-1" />)

    expect(await screen.findByRole('heading', { name: 'KL-00000001' })).toBeInTheDocument()
    expect(screen.queryByRole('heading', { name: 'KL-00000002' })).not.toBeInTheDocument()
    expect(screen.getByRole('link', { name: "Back to today's route" })).toHaveAttribute(
      'href',
      '/driver',
    )
  })

  it('shows all assigned stops in route order with their item details', async () => {
    vi.stubGlobal('fetch', vi.fn().mockResolvedValue(Response.json({
      driverName: 'Sam Driver',
      pickupDate: '2026-12-15',
      vehicleRegistration: 'ABC123',
      stops: [
        {
          bookingId: 'booking-2',
          reference: 'KL-00000002',
          address: '2 Queen Street',
          accessNotes: 'Use rear entrance',
          suburb: 'Auckland Central',
          slot: 'Morning',
          status: 'Assigned',
          latitude: -36.8485,
          longitude: 174.7633,
          items: [
            { sizePreset: 'Small', weightKg: 2 },
            { sizePreset: 'Medium', weightKg: 5 },
          ],
        },
        {
          bookingId: 'booking-1',
          reference: 'KL-00000001',
          address: '1 Queen Street',
          accessNotes: null,
          suburb: 'Auckland Central',
          slot: 'Afternoon',
          status: 'Assigned',
          items: [{ sizePreset: 'Medium', weightKg: 5 }],
        },
        ...[3, 4, 5].map((number) => ({
          bookingId: `booking-${number}`,
          reference: `KL-0000000${number}`,
          address: `${number} Queen Street`,
          accessNotes: null,
          suburb: 'Auckland Central',
          slot: 'Morning',
          status: 'Assigned',
          items: [{ sizePreset: 'Small', weightKg: number }],
        })),
      ],
    })))
    render(<DriverRoute apiBaseUrl="" />)

    const routeStops = await screen.findByRole('list', { name: "Today's route stops" })
    expect(routeStops.children).toHaveLength(5)
    expect(within(routeStops).getAllByRole('heading').map((heading) => heading.textContent))
      .toEqual([
        'KL-00000002',
        'KL-00000001',
        'KL-00000003',
        'KL-00000004',
        'KL-00000005',
      ])
    expect(screen.getByText('Access notes: Use rear entrance')).toBeInTheDocument()
    expect(screen.getAllByText('Access notes: None provided')).toHaveLength(4)
    expect(screen.getByText('Time slot: Afternoon')).toBeInTheDocument()
    expect(screen.getByText('Address: 2 Queen Street — Auckland Central')).toBeInTheDocument()
    expect(screen.getByText('2 items')).toBeInTheDocument()
    expect(screen.getByText('Small — 2 kg')).toBeInTheDocument()
    expect(screen.getAllByRole('button', { name: 'Start' })).toHaveLength(5)
    const navigateLinks = screen.getAllByRole('link', { name: 'Navigate' })
    expect(navigateLinks[0]).toHaveAttribute(
      'href',
      'https://www.google.com/maps/dir/?api=1&destination=-36.8485%2C174.7633',
    )
    expect(navigateLinks[1]).toHaveAttribute(
      'href',
      'https://www.google.com/maps/dir/?api=1&destination=1+Queen+Street%2C+Auckland+Central',
    )
    expect(screen.getByRole('link', { name: 'openrouteservice' })).toHaveAttribute(
      'href',
      'https://openrouteservice.org/',
    )
    expect(screen.getByRole('link', { name: 'OpenStreetMap contributors' })).toHaveAttribute(
      'href',
      'https://www.openstreetmap.org/copyright',
    )
  })

  it('shows when there is no route for today', async () => {
    vi.stubGlobal('fetch', vi.fn().mockResolvedValue(new Response(null, { status: 404 })))
    render(<DriverRoute apiBaseUrl="" />)

    expect(await screen.findByText('No pickups assigned today')).toHaveAttribute('role', 'status')
  })

  it('marks a cancelled stop when the route is refreshed', async () => {
    vi.stubGlobal('fetch', vi.fn().mockResolvedValue(Response.json({
      driverName: 'Sam Driver',
      pickupDate: '2026-12-15',
      vehicleRegistration: 'ABC123',
      stops: [{
        bookingId: 'booking-1',
        reference: 'KL-00000001',
        address: '1 Queen Street',
        accessNotes: null,
        suburb: 'Auckland Central',
        slot: 'Morning',
        status: 'Cancelled',
        items: [{ sizePreset: 'Small', weightKg: 2 }],
      }],
    })))
    render(<DriverRoute apiBaseUrl="" />)

    expect(await screen.findByText('Cancelled')).toHaveAttribute('role', 'status')
  })

  it('shows the server validation message when no failure reason is selected', async () => {
    const route = {
      driverName: 'Sam Driver',
      pickupDate: '2026-12-15',
      vehicleRegistration: 'ABC123',
      stops: [{
        bookingId: 'booking-1',
        reference: 'KL-00000001',
        address: '1 Queen Street',
        accessNotes: null,
        suburb: 'Auckland Central',
        slot: 'Morning',
        status: 'En route',
        arrivedAt: null,
        failureReason: null,
        failureNote: null,
        items: [{ sizePreset: 'Small', weightKg: 2 }],
      }],
    }
    const fetchMock = vi.fn()
      .mockResolvedValueOnce(Response.json(route))
      .mockResolvedValueOnce(Response.json({
        errors: { reason: ['Select a reason'] },
      }, { status: 400 }))
    vi.stubGlobal('fetch', fetchMock)
    render(<DriverRoute apiBaseUrl="" />)

    fireEvent.click(await screen.findByRole('button', { name: 'Mark failed' }))
    fireEvent.click(screen.getByRole('button', { name: 'Save failure' }))

    expect(await screen.findByRole('alert')).toHaveTextContent('Select a reason')
    expect(fetchMock).toHaveBeenLastCalledWith(
      expect.stringMatching(/\/api\/driver\/route\/stops\/booking-1\/failed\?date=/),
      {
        method: 'POST',
        credentials: 'include',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({ reason: '', note: '' }),
      },
    )
  })

  it('submits an Other reason and note, then displays the saved failure', async () => {
    const enRoute = {
      driverName: 'Sam Driver',
      pickupDate: '2026-12-15',
      vehicleRegistration: 'ABC123',
      stops: [{
        bookingId: 'booking-1',
        reference: 'KL-00000001',
        address: '1 Queen Street',
        accessNotes: null,
        suburb: 'Auckland Central',
        slot: 'Morning',
        status: 'En route',
        arrivedAt: null,
        failureReason: null,
        failureNote: null,
        items: [{ sizePreset: 'Small', weightKg: 2 }],
      }],
    }
    const failed = {
      ...enRoute,
      stops: [{
        ...enRoute.stops[0],
        status: 'Failed',
        failureReason: 'Other',
        failureNote: 'Collection point was closed',
      }],
    }
    const fetchMock = vi.fn()
      .mockResolvedValueOnce(Response.json(enRoute))
      .mockResolvedValueOnce(new Response(null, { status: 204 }))
      .mockResolvedValueOnce(Response.json(failed))
    vi.stubGlobal('fetch', fetchMock)
    render(<DriverRoute apiBaseUrl="" />)

    fireEvent.click(await screen.findByRole('button', { name: 'Mark failed' }))
    fireEvent.change(screen.getByRole('combobox', { name: 'Failure reason' }), {
      target: { value: 'Other' },
    })
    fireEvent.change(screen.getByRole('textbox', { name: 'Failure note' }), {
      target: { value: 'Collection point was closed' },
    })
    fireEvent.click(screen.getByRole('button', { name: 'Save failure' }))

    expect(await screen.findByText('Failure reason: Other')).toBeInTheDocument()
    expect(screen.getByText('Failure note: Collection point was closed')).toBeInTheDocument()
    expect(fetchMock).toHaveBeenNthCalledWith(
      2,
      expect.stringMatching(/\/api\/driver\/route\/stops\/booking-1\/failed\?date=/),
      {
        method: 'POST',
        credentials: 'include',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({ reason: 'Other', note: 'Collection point was closed' }),
      },
    )
  })

  it('refreshes after collection and marks the following assigned stop as next', async () => {
    const beforeCollection = {
      driverName: 'Sam Driver',
      pickupDate: '2026-12-15',
      vehicleRegistration: 'ABC123',
      stops: [
        {
          bookingId: 'booking-1',
          reference: 'KL-00000001',
          address: '1 Queen Street',
          accessNotes: null,
          suburb: 'Auckland Central',
          slot: 'Morning',
          status: 'En route',
          arrivedAt: null,
          items: [{ sizePreset: 'Small', weightKg: 2 }],
        },
        {
          bookingId: 'booking-2',
          reference: 'KL-00000002',
          address: '2 Queen Street',
          accessNotes: null,
          suburb: 'Auckland Central',
          slot: 'Morning',
          status: 'Assigned',
          arrivedAt: null,
          items: [{ sizePreset: 'Small', weightKg: 2 }],
        },
      ],
    }
    const afterCollection = {
      ...beforeCollection,
      stops: [
        { ...beforeCollection.stops[0], status: 'Collected' },
        beforeCollection.stops[1],
      ],
    }
    const fetchMock = vi.fn()
      .mockResolvedValueOnce(Response.json(beforeCollection))
      .mockResolvedValueOnce(new Response(null, { status: 204 }))
      .mockResolvedValueOnce(Response.json(afterCollection))
    vi.stubGlobal('fetch', fetchMock)
    render(<DriverRoute apiBaseUrl="" />)

    fireEvent.click(await screen.findByRole('button', { name: 'Collected' }))

    const nextStopLabel = await screen.findByText('Next stop')
    expect(within(nextStopLabel.closest('article')!).getByRole('heading'))
      .toHaveTextContent('KL-00000002')
    expect(fetchMock).toHaveBeenNthCalledWith(
      2,
      expect.stringMatching(/\/api\/driver\/route\/stops\/booking-1\/collect\?date=/),
      { method: 'POST', credentials: 'include' },
    )
  })
})
