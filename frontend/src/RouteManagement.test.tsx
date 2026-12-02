import { fireEvent, render, screen, waitFor, within } from '@testing-library/react'
import { afterEach, describe, expect, it, vi } from 'vitest'
import RouteManagement from './RouteManagement'

const pickups = [
  {
    id: 'booking-1',
    reference: 'KL-00000001',
    pickupDate: '2026-12-15',
    slot: 'Morning',
    suburb: 'Mount Eden',
    weightKg: 2,
    volumeM3: 0.006,
  },
  {
    id: 'booking-2',
    reference: 'KL-00000002',
    pickupDate: '2026-12-15',
    slot: 'Afternoon',
    suburb: 'Grey Lynn',
    weightKg: 3,
    volumeM3: 0.006,
  },
]

const driver = {
  driverId: 'driver-1',
  driverName: 'Sam Driver',
  vehicleId: 'vehicle-1',
  vehicleRegistration: 'ABC123',
  maxLoadKg: 100,
  cargoVolumeM3: 1,
}

const route = {
  id: 'route-1',
  driverId: 'driver-1',
  driverName: 'Sam Driver',
  pickupDate: '2026-12-15',
  vehicleId: 'vehicle-1',
  vehicleRegistration: 'ABC123',
  stops: [
    {
      bookingId: 'booking-1',
      reference: 'KL-00000001',
      address: '1 Queen Street',
      accessNotes: null,
      suburb: 'Auckland Central',
      slot: 'Morning',
      status: 'Assigned',
      sequenceNumber: 1,
      items: [],
    },
    {
      bookingId: 'booking-2',
      reference: 'KL-00000002',
      address: '2 Queen Street',
      accessNotes: null,
      suburb: 'Auckland Central',
      slot: 'Morning',
      status: 'Assigned',
      sequenceNumber: 2,
      items: [],
    },
  ],
}

afterEach(() => {
  vi.unstubAllGlobals()
})

describe('RouteManagement', () => {
  it('assigns scheduled pickups in the coordinator-selected order', async () => {
    const fetchMock = vi.fn()
      .mockResolvedValueOnce(Response.json(pickups))
      .mockResolvedValueOnce(Response.json([driver]))
      .mockResolvedValueOnce(Response.json([]))
      .mockResolvedValueOnce(Response.json({ routeId: 'route-1', status: 'Approved' }))
      .mockResolvedValueOnce(Response.json([]))
      .mockResolvedValueOnce(Response.json([driver]))
      .mockResolvedValueOnce(Response.json([route]))
    vi.stubGlobal('fetch', fetchMock)
    render(<RouteManagement apiBaseUrl="" />)

    const firstPickup = await screen.findByRole('checkbox', { name: /KL-00000001/ })
    const secondPickup = screen.getByRole('checkbox', { name: /KL-00000002/ })
    fireEvent.click(firstPickup)
    fireEvent.click(secondPickup)
    fireEvent.click(screen.getByRole('button', { name: 'Move KL-00000002 up' }))
    fireEvent.click(screen.getByRole('button', { name: 'Assign and confirm route' }))

    expect(await screen.findByText('Pickups assigned and route confirmed.')).toBeInTheDocument()
    await waitFor(() => expect(fetchMock).toHaveBeenCalledTimes(7))
    expect(fetchMock.mock.calls[3][0]).toBe('/api/coordinator/routes')
    expect(JSON.parse(fetchMock.mock.calls[3][1].body as string)).toEqual({
      driverId: 'driver-1',
      pickupDate: expect.any(String),
      bookingIds: ['booking-2', 'booking-1'],
    })
    expect(await screen.findByRole('heading', { name: /Sam Driver.s route/ })).toBeInTheDocument()
  })

  it('saves a changed order for an existing route', async () => {
    const fetchMock = vi.fn()
      .mockResolvedValueOnce(Response.json([]))
      .mockResolvedValueOnce(Response.json([driver]))
      .mockResolvedValueOnce(Response.json([route]))
      .mockResolvedValueOnce(new Response(null, { status: 204 }))
      .mockResolvedValueOnce(Response.json([]))
      .mockResolvedValueOnce(Response.json([driver]))
      .mockResolvedValueOnce(Response.json([{
        ...route,
        stops: [...route.stops].reverse().map((stop, index) => ({
          ...stop,
          sequenceNumber: index + 1,
        })),
      }]))
    vi.stubGlobal('fetch', fetchMock)
    render(<RouteManagement apiBaseUrl="" />)

    const stopList = await screen.findByRole('list', { name: 'Assigned route stops' })
    fireEvent.click(within(stopList).getByRole('button', { name: 'Move route stop KL-00000002 up' }))
    fireEvent.click(screen.getByRole('button', { name: 'Save stop order' }))

    expect(await screen.findByText('Route stop order saved.')).toBeInTheDocument()
    await waitFor(() => expect(fetchMock).toHaveBeenCalledTimes(7))
    expect(fetchMock.mock.calls[3][0]).toBe('/api/coordinator/routes/route-1/stops')
    expect(JSON.parse(fetchMock.mock.calls[3][1].body as string)).toEqual({
      bookingIds: ['booking-2', 'booking-1'],
    })
  })
})
