import { fireEvent, render, screen, waitFor, within } from '@testing-library/react'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import VehicleManagement from './VehicleManagement'

beforeEach(() => {
  vi.stubGlobal('fetch', vi.fn())
})

afterEach(() => {
  vi.unstubAllGlobals()
})

describe('VehicleManagement', () => {
  it('creates a vehicle and displays its registration and capacity', async () => {
    vi.mocked(fetch)
      .mockResolvedValueOnce(Response.json([]))
      .mockResolvedValueOnce(new Response(null, { status: 201 }))
      .mockResolvedValueOnce(Response.json([
        {
          id: 'vehicle-1',
          registration: 'ABC123',
          maxLoadKg: 800,
          cargoVolumeM3: 6,
          isAvailable: true,
        },
      ]))
    render(<VehicleManagement apiBaseUrl="" />)

    fireEvent.change(screen.getByLabelText('Registration'), { target: { value: 'ABC123' } })
    fireEvent.change(screen.getByLabelText('Maximum load (kg)'), { target: { value: '800' } })
    fireEvent.change(screen.getByLabelText('Cargo volume (m³)'), { target: { value: '6' } })
    fireEvent.submit(screen.getByRole('form', { name: 'Add vehicle' }))

    const row = (await screen.findByRole('cell', { name: 'ABC123' })).closest('tr')!
    expect(within(row).getByRole('cell', { name: '800 kg' })).toBeInTheDocument()
    expect(within(row).getByRole('cell', { name: '6 m³' })).toBeInTheDocument()
    expect(within(row).getByRole('cell', { name: 'Available' })).toBeInTheDocument()
    expect(fetch).toHaveBeenNthCalledWith(
      2,
      '/api/coordinator/vehicles',
      expect.objectContaining({ method: 'POST' }),
    )
  })

  it('rejects a non-positive load with the required message without submitting', async () => {
    vi.mocked(fetch).mockResolvedValueOnce(Response.json([]))
    render(<VehicleManagement apiBaseUrl="" />)
    await screen.findByText('No vehicles yet.')

    fireEvent.change(screen.getByLabelText('Registration'), { target: { value: 'ABC123' } })
    fireEvent.change(screen.getByLabelText('Maximum load (kg)'), { target: { value: '0' } })
    fireEvent.change(screen.getByLabelText('Cargo volume (m³)'), { target: { value: '6' } })
    fireEvent.submit(screen.getByRole('form', { name: 'Add vehicle' }))

    expect(screen.getByText('Load must be greater than 0.')).toBeInTheDocument()
    expect(screen.getByLabelText('Maximum load (kg)')).toHaveAttribute('aria-invalid', 'true')
    expect(fetch).toHaveBeenCalledTimes(1)
  })

  it('updates capacity and availability when editing a vehicle', async () => {
    const availableVehicle = {
      id: 'vehicle-1',
      registration: 'ABC123',
      maxLoadKg: 800,
      cargoVolumeM3: 6,
      isAvailable: true,
    }
    vi.mocked(fetch)
      .mockResolvedValueOnce(Response.json([availableVehicle]))
      .mockResolvedValueOnce(new Response(null, { status: 204 }))
      .mockResolvedValueOnce(Response.json([
        { ...availableVehicle, maxLoadKg: 1200, cargoVolumeM3: 8, isAvailable: false },
      ]))
    render(<VehicleManagement apiBaseUrl="" />)

    fireEvent.click(await screen.findByRole('button', { name: 'Edit ABC123' }))
    fireEvent.change(screen.getByLabelText('Maximum load (kg)'), { target: { value: '1200' } })
    fireEvent.change(screen.getByLabelText('Cargo volume (m³)'), { target: { value: '8' } })
    fireEvent.click(screen.getByLabelText('Available for assignment and planning'))
    fireEvent.submit(screen.getByRole('form', { name: 'Edit vehicle' }))

    await waitFor(() => {
      expect(fetch).toHaveBeenNthCalledWith(
        2,
        '/api/coordinator/vehicles/vehicle-1',
        expect.objectContaining({
          method: 'PUT',
          body: JSON.stringify({
            registration: 'ABC123',
            maxLoadKg: 1200,
            cargoVolumeM3: 8,
            isAvailable: false,
          }),
        }),
      )
    })
    const row = (await screen.findByRole('cell', { name: 'ABC123' })).closest('tr')!
    expect(within(row).getByRole('cell', { name: '1200 kg' })).toBeInTheDocument()
    expect(within(row).getByRole('cell', { name: '8 m³' })).toBeInTheDocument()
    expect(within(row).getByRole('cell', { name: 'Unavailable' })).toBeInTheDocument()
  })
})
