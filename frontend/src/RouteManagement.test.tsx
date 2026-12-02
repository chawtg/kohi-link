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
const noSuggestion = () => new Response(null, { status: 404 })

afterEach(() => {
  vi.unstubAllGlobals()
})

describe('RouteManagement', () => {
  it('assigns scheduled pickups in the coordinator-selected order', async () => {
    const fetchMock = vi.fn()
      .mockResolvedValueOnce(Response.json(pickups))
      .mockResolvedValueOnce(Response.json([driver]))
      .mockResolvedValueOnce(Response.json([]))
      .mockResolvedValueOnce(noSuggestion())
      .mockResolvedValueOnce(Response.json({ routeId: 'route-1', status: 'Approved' }))
      .mockResolvedValueOnce(Response.json([]))
      .mockResolvedValueOnce(Response.json([driver]))
      .mockResolvedValueOnce(Response.json([route]))
      .mockResolvedValueOnce(noSuggestion())
    vi.stubGlobal('fetch', fetchMock)
    render(<RouteManagement apiBaseUrl="" />)

    const firstPickup = await screen.findByRole('checkbox', { name: /KL-00000001/ })
    const secondPickup = screen.getByRole('checkbox', { name: /KL-00000002/ })
    fireEvent.click(firstPickup)
    fireEvent.click(secondPickup)
    fireEvent.click(screen.getByRole('button', { name: 'Move KL-00000002 up' }))
    fireEvent.click(screen.getByRole('button', { name: 'Assign and confirm route' }))

    expect(await screen.findByText('Pickups assigned and route confirmed.')).toBeInTheDocument()
    await waitFor(() => expect(fetchMock).toHaveBeenCalledTimes(9))
    expect(fetchMock.mock.calls[4][0]).toBe('/api/coordinator/routes')
    expect(JSON.parse(fetchMock.mock.calls[4][1].body as string)).toEqual({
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
      .mockResolvedValueOnce(noSuggestion())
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
      .mockResolvedValueOnce(noSuggestion())
    vi.stubGlobal('fetch', fetchMock)
    render(<RouteManagement apiBaseUrl="" />)

    const stopList = await screen.findByRole('list', { name: 'Assigned route stops' })
    fireEvent.click(within(stopList).getByRole('button', { name: 'Move route stop KL-00000002 up' }))
    fireEvent.click(screen.getByRole('button', { name: 'Save stop order' }))

    expect(await screen.findByText('Route stop order saved.')).toBeInTheDocument()
    await waitFor(() => expect(fetchMock).toHaveBeenCalledTimes(9))
    expect(fetchMock.mock.calls[4][0]).toBe('/api/coordinator/routes/route-1/stops')
    expect(JSON.parse(fetchMock.mock.calls[4][1].body as string)).toEqual({
      bookingIds: ['booking-2', 'booking-1'],
    })
  })

  it('suggests a draft route with departure, planned arrival, waiting and unassigned reason', async () => {
    const suggestion = {
      planningRunId: 'run-1',
      pickupDate: '2026-12-15',
      createdAt: '2026-12-14T20:00:00Z',
      longWaitMinutes: 60,
      routes: [{
        ...route,
        status: 'Draft',
        plannedDepartureAt: '2026-12-14T20:00:00Z',
        totalTravelTimeSeconds: 3600,
        totalWaitingTimeSeconds: 3700,
        stops: [{
          ...route.stops[0],
          plannedArrivalAt: '2026-12-14T22:01:40Z',
          waitingTimeSeconds: 3700,
        }],
      }],
      unassigned: [{
        bookingId: 'booking-2',
        reference: 'KL-00000002',
        reason: 'Over capacity',
      }],
    }
    const fetchMock = vi.fn()
      .mockResolvedValueOnce(Response.json(pickups))
      .mockResolvedValueOnce(Response.json([driver]))
      .mockResolvedValueOnce(Response.json([]))
      .mockResolvedValueOnce(noSuggestion())
      .mockResolvedValueOnce(Response.json(suggestion))
      .mockResolvedValueOnce(Response.json(pickups))
      .mockResolvedValueOnce(Response.json([driver]))
      .mockResolvedValueOnce(Response.json([]))
      .mockResolvedValueOnce(Response.json(suggestion))
    vi.stubGlobal('fetch', fetchMock)
    render(<RouteManagement apiBaseUrl="" />)

    fireEvent.click(await screen.findByRole('button', { name: 'Suggest routes' }))

    expect(await screen.findByRole('heading', { name: 'Suggested routes — draft' }))
      .toBeInTheDocument()
    expect(screen.getByText(/Planned depot departure:/)).toBeInTheDocument()
    expect(screen.getByText(/Planned arrival:/)).toBeInTheDocument()
    expect(screen.getByText('Waiting time: 1 hr 2 min — Long wait')).toBeInTheDocument()
    expect(screen.getByRole('list', { name: 'Unassigned pickups' }))
      .toHaveTextContent('KL-00000002 — Over capacity')
    expect(JSON.parse(fetchMock.mock.calls[4][1].body as string)).toEqual({
      pickupDate: expect.any(String),
      driverIds: ['driver-1'],
    })
  })

  it('shows a rejected suggestion error and keeps manual assignment available', async () => {
    const fetchMock = vi.fn()
      .mockResolvedValueOnce(Response.json(pickups))
      .mockResolvedValueOnce(Response.json([driver]))
      .mockResolvedValueOnce(Response.json([]))
      .mockResolvedValueOnce(noSuggestion())
      .mockResolvedValueOnce(Response.json(
        {
          title: 'Route suggestion could not be verified',
          detail: 'The route service returned a stop outside its time window. '
            + 'You can still assign pickups manually.',
        },
        { status: 502 },
      ))
      .mockResolvedValueOnce(Response.json({ routeId: 'route-1', status: 'Approved' }))
      .mockResolvedValueOnce(Response.json(pickups))
      .mockResolvedValueOnce(Response.json([driver]))
      .mockResolvedValueOnce(Response.json([route]))
      .mockResolvedValueOnce(noSuggestion())
    vi.stubGlobal('fetch', fetchMock)
    render(<RouteManagement apiBaseUrl="" />)

    fireEvent.click(await screen.findByRole('button', { name: 'Suggest routes' }))

    expect(await screen.findByRole('alert')).toHaveTextContent(
      'The route service returned a stop outside its time window.',
    )
    const pickupCheckbox = screen.getByRole('checkbox', { name: /KL-00000001/ })
    fireEvent.click(pickupCheckbox)
    fireEvent.click(screen.getByRole('button', { name: 'Assign and confirm route' }))

    expect(await screen.findByText('Pickups assigned and route confirmed.'))
      .toBeInTheDocument()
    await waitFor(() => expect(fetchMock).toHaveBeenCalledTimes(10))
  })

  it('requires selecting up to three drivers when more than three are available', async () => {
    const drivers = [1, 2, 3, 4].map((number) => ({
      ...driver,
      driverId: `driver-${number}`,
      driverName: `Driver ${number}`,
      vehicleId: `vehicle-${number}`,
    }))
    const suggestion = {
      planningRunId: 'run-1',
      pickupDate: '2026-12-15',
      createdAt: '2026-12-14T20:00:00Z',
      longWaitMinutes: 60,
      routes: [],
      unassigned: [],
    }
    const fetchMock = vi.fn()
      .mockResolvedValueOnce(Response.json(pickups))
      .mockResolvedValueOnce(Response.json(drivers))
      .mockResolvedValueOnce(Response.json([]))
      .mockResolvedValueOnce(noSuggestion())
      .mockResolvedValueOnce(Response.json(suggestion))
      .mockResolvedValueOnce(Response.json(pickups))
      .mockResolvedValueOnce(Response.json(drivers))
      .mockResolvedValueOnce(Response.json([]))
      .mockResolvedValueOnce(Response.json(suggestion))
    vi.stubGlobal('fetch', fetchMock)
    render(<RouteManagement apiBaseUrl="" />)

    const suggestButton = await screen.findByRole('button', { name: 'Suggest routes' })
    expect(suggestButton).toBeDisabled()
    fireEvent.click(screen.getByLabelText('Driver 1 — ABC123'))
    fireEvent.click(screen.getByLabelText('Driver 2 — ABC123'))
    fireEvent.click(suggestButton)

    await screen.findByRole('heading', { name: 'Suggested routes — draft' })
    expect(JSON.parse(fetchMock.mock.calls[4][1].body as string).driverIds)
      .toEqual(['driver-1', 'driver-2'])
  })

  it('shows no available drivers for the selected date', async () => {
    vi.stubGlobal('fetch', vi.fn()
      .mockResolvedValueOnce(Response.json(pickups))
      .mockResolvedValueOnce(Response.json([]))
      .mockResolvedValueOnce(Response.json([]))
      .mockResolvedValueOnce(noSuggestion()))
    render(<RouteManagement apiBaseUrl="" />)

    expect(await screen.findByText('No available drivers')).toBeInTheDocument()
  })
})
