import { render, screen, within } from '@testing-library/react'
import { afterEach, describe, expect, it, vi } from 'vitest'
import DriverRoute from './DriverRoute'

afterEach(() => {
  vi.unstubAllGlobals()
})

describe('DriverRoute', () => {
  it('shows assigned stops in their saved route order', async () => {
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
          items: [{ sizePreset: 'Small', weightKg: 2 }],
        },
        {
          bookingId: 'booking-1',
          reference: 'KL-00000001',
          address: '1 Queen Street',
          accessNotes: null,
          suburb: 'Auckland Central',
          slot: 'Afternoon',
          items: [{ sizePreset: 'Medium', weightKg: 5 }],
        },
      ],
    })))
    render(<DriverRoute apiBaseUrl="" />)

    const routeStops = await screen.findByRole('list', { name: "Today's route stops" })
    expect(within(routeStops).getAllByRole('heading').map((heading) => heading.textContent))
      .toEqual(['KL-00000002', 'KL-00000001'])
    expect(screen.getByText('Access notes: Use rear entrance')).toBeInTheDocument()
    expect(screen.getByText('Small — 2 kg')).toBeInTheDocument()
  })

  it('shows when there is no route for today', async () => {
    vi.stubGlobal('fetch', vi.fn().mockResolvedValue(new Response(null, { status: 404 })))
    render(<DriverRoute apiBaseUrl="" />)

    expect(await screen.findByText('No assigned route for today.')).toBeInTheDocument()
  })
})
