import { render, screen, within } from '@testing-library/react'
import { afterEach, describe, expect, it, vi } from 'vitest'
import DriverRoute from './DriverRoute'

afterEach(() => {
  vi.unstubAllGlobals()
})

describe('DriverRoute', () => {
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
    const navigateLinks = screen.getAllByRole('link', { name: 'Navigate' })
    expect(navigateLinks[0]).toHaveAttribute(
      'href',
      'https://www.google.com/maps/dir/?api=1&destination=-36.8485%2C174.7633',
    )
    expect(navigateLinks[1]).toHaveAttribute(
      'href',
      'https://www.google.com/maps/dir/?api=1&destination=1+Queen+Street%2C+Auckland+Central',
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
})
