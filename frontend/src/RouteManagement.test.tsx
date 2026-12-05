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

async function openTab(name: string) {
  fireEvent.click(await screen.findByRole('tab', { name }))
}

afterEach(() => {
  vi.unstubAllGlobals()
  window.history.replaceState(null, '', '/')
})

describe('RouteManagement', () => {
  it('restores the selected route date from the URL', async () => {
    window.history.replaceState(null, '', '/coordinator/routes?date=2026-12-15')
    const fetchMock = vi.fn((input: RequestInfo | URL) =>
      String(input).includes('/suggestion?')
        ? Promise.resolve(noSuggestion())
        : Promise.resolve(Response.json([])))
    vi.stubGlobal('fetch', fetchMock)
    render(<RouteManagement apiBaseUrl="" />)

    expect(await screen.findByLabelText('Route pickup date')).toHaveValue('2026-12-15')
    expect(fetchMock).toHaveBeenCalledWith(
      '/api/coordinator/routes/pickups?date=2026-12-15',
      { credentials: 'include' },
    )

    fireEvent.change(screen.getByLabelText('Route pickup date'), {
      target: { value: '2026-12-16' },
    })
    expect(window.location.search).toBe('?date=2026-12-16')
    await waitFor(() => expect(fetchMock).toHaveBeenCalledWith(
      '/api/coordinator/routes/pickups?date=2026-12-16',
      { credentials: 'include' },
    ))
  })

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

    await openTab('Same-day changes')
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

    await openTab('Same-day changes')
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

  it('moves a suggested stop and displays recalculated totals and capacity violations', async () => {
    const firstStop = {
      ...route.stops[0],
      bookingId: 'booking-1',
      reference: 'KL-00000001',
      items: [{ sizePreset: 'Small', weightKg: 2 }],
      plannedArrivalAt: '2026-12-15T20:00:00Z',
      waitingTimeSeconds: 0,
    }
    const secondStop = {
      ...route.stops[1],
      bookingId: 'booking-2',
      reference: 'KL-00000002',
      items: [{ sizePreset: 'Small', weightKg: 3 }],
      plannedArrivalAt: '2026-12-15T20:30:00Z',
      waitingTimeSeconds: 0,
    }
    const suggestion = {
      planningRunId: 'run-edit-1',
      pickupDate: '2026-12-15',
      createdAt: '2026-12-14T20:00:00Z',
      longWaitMinutes: 60,
      routes: [
        {
          ...route,
          id: 'route-1',
          status: 'Draft',
          totalTravelTimeSeconds: 3600,
          totalWaitingTimeSeconds: 0,
          totalWeightKg: 2,
          totalVolumeM3: 0.006,
          maxLoadKg: 10,
          cargoVolumeM3: 0.1,
          stops: [firstStop],
        },
        {
          ...route,
          id: 'route-2',
          driverId: 'driver-2',
          driverName: 'Terry Driver',
          vehicleId: 'vehicle-2',
          vehicleRegistration: 'XYZ123',
          status: 'Draft',
          totalTravelTimeSeconds: 1800,
          totalWaitingTimeSeconds: 0,
          totalWeightKg: 3,
          totalVolumeM3: 0.006,
          maxLoadKg: 10,
          cargoVolumeM3: 0.1,
          stops: [secondStop],
        },
      ],
      unassigned: [],
    }
    const updatedSuggestion = {
      ...suggestion,
      planningRunId: 'run-edit-2',
      routes: [
        {
          ...suggestion.routes[0],
          totalTravelTimeSeconds: 900,
          totalWeightKg: 0,
          stops: [],
        },
        {
          ...suggestion.routes[1],
          totalTravelTimeSeconds: 2700,
          totalWeightKg: 5,
          maxLoadKg: 4,
          stops: [secondStop, firstStop],
        },
      ],
    }
    const fetchMock = vi.fn()
      .mockResolvedValueOnce(Response.json(pickups))
      .mockResolvedValueOnce(Response.json([
        driver,
        { ...driver, driverId: 'driver-2', driverName: 'Terry Driver', vehicleId: 'vehicle-2' },
      ]))
      .mockResolvedValueOnce(Response.json([]))
      .mockResolvedValueOnce(Response.json(suggestion))
      .mockResolvedValueOnce(Response.json(updatedSuggestion))
      .mockResolvedValueOnce(Response.json(pickups))
      .mockResolvedValueOnce(Response.json([
        driver,
        { ...driver, driverId: 'driver-2', driverName: 'Terry Driver', vehicleId: 'vehicle-2' },
      ]))
      .mockResolvedValueOnce(Response.json([]))
      .mockResolvedValueOnce(Response.json(updatedSuggestion))
    vi.stubGlobal('fetch', fetchMock)
    render(<RouteManagement apiBaseUrl="" />)

    await openTab('Review and approve')
    expect(await screen.findByText('Weight: 2 / 10 kg')).toBeInTheDocument()
    const moveButtons = await screen.findAllByRole('button', { name: 'Move pickup' })
    fireEvent.click(moveButtons[0])

    expect(await screen.findByText('Pickup moved and route times recalculated.'))
      .toBeInTheDocument()
    expect(await screen.findByText('Weight: 5 / 4 kg — Exceeds by 1 kg'))
      .toBeInTheDocument()
    expect(screen.getByText((_, element) =>
      element?.tagName === 'P'
      && element.textContent?.includes('Estimated travel time: 45 min') === true,
    )).toBeInTheDocument()
    expect(fetchMock.mock.calls[4][0]).toBe(
      '/api/coordinator/routes/suggestion/run-edit-1/stops/booking-1/move',
    )
    expect(JSON.parse(fetchMock.mock.calls[4][1].body as string)).toEqual({
      sourceRouteId: 'route-1',
      targetRouteId: 'route-2',
    })
  })

  it('approves a draft route and surfaces capacity excess from the API', async () => {
    const suggestion = {
      planningRunId: 'run-approve-1',
      pickupDate: '2026-12-15',
      createdAt: '2026-12-14T20:00:00Z',
      longWaitMinutes: 60,
      routes: [{
        ...route,
        id: 'draft-route',
        status: 'Draft',
        totalWeightKg: 12,
        totalVolumeM3: 0.02,
        maxLoadKg: 10,
        cargoVolumeM3: 0.01,
      }],
      unassigned: [],
    }
    const fetchMock = vi.fn()
      .mockResolvedValueOnce(Response.json(pickups))
      .mockResolvedValueOnce(Response.json([driver]))
      .mockResolvedValueOnce(Response.json([]))
      .mockResolvedValueOnce(Response.json(suggestion))
      .mockResolvedValueOnce(Response.json(
        { errors: { routeId: ['Vehicle capacity exceeded by 2 kg and 0.01 m³.'] } },
        { status: 409 },
      ))
    vi.stubGlobal('fetch', fetchMock)
    render(<RouteManagement apiBaseUrl="" />)

    await openTab('Review and approve')
    expect(await screen.findByText('Weight: 12 / 10 kg — Exceeds by 2 kg'))
      .toBeInTheDocument()
    fireEvent.click(await screen.findByRole('button', { name: "Approve Sam Driver's route" }))

    // Approving asks for confirmation and says what the driver will see
    expect(await screen.findByRole('dialog', { name: "Approve Sam Driver's route?" }))
      .toHaveTextContent('Sam Driver will see this route with 2 stops in the order shown')
    expect(fetchMock).toHaveBeenCalledTimes(4)
    fireEvent.click(screen.getByRole('button', { name: 'Approve route' }))

    expect(await screen.findByRole('alert'))
      .toHaveTextContent('Vehicle capacity exceeded by 2 kg and 0.01 m³.')
    expect(fetchMock.mock.calls[4][0]).toBe('/api/coordinator/routes/draft-route/approve')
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
    fireEvent.click(screen.getByRole('button', { name: 'Assign pickups manually' }))
    const pickupCheckbox = await screen.findByRole('checkbox', { name: /KL-00000001/ })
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
