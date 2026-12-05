import { fireEvent, render, screen, waitFor, within } from '@testing-library/react'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import DriverShiftManagement from './DriverShiftManagement'

beforeEach(() => {
  vi.stubGlobal('fetch', vi.fn())
})

afterEach(() => {
  vi.unstubAllGlobals()
})

describe('DriverShiftManagement', () => {
  it('saves a driver shift with its vehicle and displays the scheduled driver', async () => {
    let savedShift: {
      driverId: string
      shiftDate: string
      startTime: string
      endTime: string
      vehicleId: string
    } | null = null
    vi.mocked(fetch).mockImplementation(async (input, init) => {
      const url = String(input)
      if (url.endsWith('/api/coordinator/drivers')) {
        return Response.json([{ id: 'driver-1', name: 'Sam Driver', email: 'sam@example.com' }])
      }
      if (url.includes('/api/coordinator/vehicles/available')) {
        return Response.json([{ id: 'vehicle-1', registration: 'VAN123' }])
      }
      if (url.includes('/api/coordinator/shifts')) {
        if (init?.method === 'POST') {
          savedShift = JSON.parse(String(init.body))
          return new Response(null, { status: 204 })
        }
        return Response.json(savedShift
          ? [{
            ...savedShift,
            driverName: 'Sam Driver',
            vehicleRegistration: 'VAN123',
          }]
          : [])
      }
      throw new Error(`Unexpected request: ${url}`)
    })

    render(<DriverShiftManagement apiBaseUrl="" />)
    await waitFor(() =>
      expect(screen.getByLabelText('Vehicle')).toHaveValue('vehicle-1'))
    fireEvent.submit(screen.getByRole('form', { name: 'Set driver shift' }))

    const row = (await screen.findByRole('cell', { name: 'Sam Driver' })).closest('tr')!
    expect(within(row).getByRole('cell', { name: '09:00 to 17:00' })).toBeInTheDocument()
    expect(within(row).getByRole('cell', { name: 'VAN123' })).toBeInTheDocument()
    expect(savedShift).toMatchObject({
      driverId: 'driver-1',
      startTime: '09:00',
      endTime: '17:00',
      vehicleId: 'vehicle-1',
    })
    expect(fetch).toHaveBeenCalledWith(
      '/api/coordinator/shifts',
      expect.objectContaining({ method: 'POST' }),
    )
  })

  it('shows a server validation message when the shift is rejected', async () => {
    vi.mocked(fetch).mockImplementation(async (input, init) => {
      const url = String(input)
      if (url.endsWith('/api/coordinator/drivers')) {
        return Response.json([{ id: 'driver-1', name: 'Sam Driver', email: 'sam@example.com' }])
      }
      if (url.includes('/api/coordinator/vehicles/available')) {
        return Response.json([{ id: 'vehicle-1', registration: 'VAN123' }])
      }
      if (url.includes('/api/coordinator/shifts') && init?.method === 'POST') {
        return Response.json({
          errors: { endTime: ['End time must be later than start time.'] },
        }, { status: 400 })
      }
      if (url.includes('/api/coordinator/shifts')) return Response.json([])
      throw new Error(`Unexpected request: ${url}`)
    })

    render(<DriverShiftManagement apiBaseUrl="" />)
    await waitFor(() =>
      expect(screen.getByLabelText('Vehicle')).toHaveValue('vehicle-1'))
    fireEvent.change(screen.getByLabelText('End time'), { target: { value: '08:00' } })
    fireEvent.submit(screen.getByRole('form', { name: 'Set driver shift' }))

    expect(await screen.findByText('End time must be later than start time.'))
      .toBeInTheDocument()
    await waitFor(() => expect(fetch).toHaveBeenCalledWith(
      '/api/coordinator/shifts',
      expect.objectContaining({ method: 'POST' }),
    ))
  })
})
