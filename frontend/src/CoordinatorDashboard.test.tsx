import { act, render, screen, within } from '@testing-library/react'
import { afterEach, describe, expect, it, vi } from 'vitest'
import CoordinatorDashboard from './CoordinatorDashboard'

function createRoute(id: string, driverName: string, statuses: string[]) {
  return {
    id,
    driverName,
    vehicleRegistration: `${id.toUpperCase()}123`,
    stops: statuses.map((status, index) => ({
      bookingId: `${id}-pickup-${index}`,
      reference: `KL-${id}-${index}`,
      suburb: 'Mount Eden',
      status,
      failureReason: status === 'Failed' ? 'Items not ready' : null,
      failureNote: status === 'Failed' ? 'Customer asked us to return later.' : null,
    })),
  }
}

afterEach(() => {
  vi.useRealTimers()
  vi.unstubAllGlobals()
})

describe('CoordinatorDashboard', () => {
  it('shows each route, driver and pickup count by status', async () => {
    vi.stubGlobal('fetch', vi.fn().mockResolvedValue(Response.json([
      createRoute('route-1', 'Sam Driver', ['Assigned', 'Assigned', 'En route', 'Collected', 'Failed']),
      createRoute('route-2', 'Alex Driver', ['Assigned', 'En route', 'En route', 'Collected', 'Failed']),
      createRoute('route-3', 'Jo Driver', ['Assigned', 'Assigned', 'En route', 'Failed', 'Failed']),
    ])))
    render(<CoordinatorDashboard apiBaseUrl="" />)

    const samRoute = (await screen.findByRole('heading', { name: 'Sam Driver' })).closest('article')
    expect(await screen.findByRole('heading', { name: 'Alex Driver' })).toBeInTheDocument()
    expect(screen.getByRole('heading', { name: 'Jo Driver' })).toBeInTheDocument()
    expect(within(samRoute!).getByText('5 pickups')).toBeInTheDocument()
    expect(within(samRoute!).getByText('2', { selector: 'dd' })).toBeInTheDocument()
    expect(within(samRoute!).getAllByText('1', { selector: 'dd' })).toHaveLength(3)
    expect(screen.getAllByText(/^\d+ pickups$/)).toHaveLength(3)
  })

  it('refreshes pickup statuses automatically every 30 seconds', async () => {
    vi.useFakeTimers()
    vi.setSystemTime(new Date('2026-12-02T23:00:00.000Z'))
    const fetchMock = vi.fn()
      .mockResolvedValueOnce(Response.json([
        createRoute('route-1', 'Sam Driver', ['Assigned']),
      ]))
      .mockResolvedValueOnce(Response.json([
        createRoute('route-1', 'Sam Driver', ['Collected']),
      ]))
    vi.stubGlobal('fetch', fetchMock)
    render(<CoordinatorDashboard apiBaseUrl="" />)

    await act(async () => {
      await Promise.resolve()
    })
    expect(screen.getByText('Assigned', { selector: 'dt' })).toBeInTheDocument()
    expect(fetchMock).toHaveBeenCalledTimes(1)

    await act(async () => {
      await vi.advanceTimersByTimeAsync(30_000)
    })

    expect(fetchMock).toHaveBeenCalledTimes(2)
    expect(screen.getByText('Collected', { selector: 'dt' })).toBeInTheDocument()
    expect(fetchMock.mock.calls[0][0]).toBe('/api/coordinator/routes?date=2026-12-03')
  })

  it('highlights failed pickups with their reason and note', async () => {
    vi.stubGlobal('fetch', vi.fn().mockResolvedValue(Response.json([
      createRoute('route-1', 'Sam Driver', ['Failed']),
    ])))
    render(<CoordinatorDashboard apiBaseUrl="" />)

    expect(await screen.findByText(/Failure reason: Items not ready/)).toBeInTheDocument()
    expect(screen.getByText(/Customer asked us to return later/)).toBeInTheDocument()
    expect(screen.getByText('KL-route-1-0').closest('li'))
      .toHaveClass('coordinator-dashboard__pickup--failed')
  })

  it('shows an empty state when there are no routes today', async () => {
    vi.stubGlobal('fetch', vi.fn().mockResolvedValue(Response.json([])))
    render(<CoordinatorDashboard apiBaseUrl="" />)

    expect(await screen.findByText('No routes today')).toBeInTheDocument()
  })

  it('summarises attention, failed pickups and routes in progress from the loaded routes', async () => {
    vi.stubGlobal('fetch', vi.fn().mockResolvedValue(Response.json([
      createRoute('route-1', 'Sam Driver', ['Collected', 'Failed', 'Assigned']),
      createRoute('route-2', 'Alex Driver', ['Assigned', 'Assigned']),
      createRoute('route-3', 'Jo Driver', ['Collected', 'Collected']),
    ])))
    render(<CoordinatorDashboard apiBaseUrl="" />)

    const stats = await screen.findByRole('group', { name: 'Today at a glance' })
    const value = (label: string) => within(stats).getByText(label).parentElement!
      .querySelector('strong')!.textContent
    expect(value('Routes needing attention')).toBe('1')
    expect(value('Failed pickups')).toBe('1')
    expect(value('Routes in progress')).toBe('1')
    const samRoute = screen.getByRole('heading', { name: 'Sam Driver' }).closest('article')!
    expect(within(samRoute).getByText('2 of 3 stops done')).toBeInTheDocument()
    expect(within(samRoute).getByRole('progressbar')).toHaveAttribute('aria-valuenow', '2')
  })
})
