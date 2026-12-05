import { fireEvent, render, screen, waitFor, within } from '@testing-library/react'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import DriverManagement from './DriverManagement'

beforeEach(() => {
  vi.stubGlobal('fetch', vi.fn())
})

afterEach(() => {
  vi.unstubAllGlobals()
})

describe('DriverManagement', () => {
  it('creates a driver and displays the account in the driver list', async () => {
    vi.mocked(fetch)
      .mockResolvedValueOnce(Response.json([]))
      .mockResolvedValueOnce(new Response(null, { status: 201 }))
      .mockResolvedValueOnce(Response.json([
        { id: 'driver-1', name: 'Sam Driver', email: 'sam@example.com' },
      ]))
    render(<DriverManagement apiBaseUrl="" />)

    fireEvent.change(screen.getByLabelText('Full name'), { target: { value: 'Sam Driver' } })
    fireEvent.change(screen.getByLabelText('Email'), { target: { value: 'sam@example.com' } })
    fireEvent.change(screen.getByLabelText(/Temporary password/), { target: { value: 'temp1234' } })
    fireEvent.submit(screen.getByRole('form', { name: 'Create driver account' }))

    const row = (await screen.findByRole('cell', { name: 'Sam Driver' })).closest('tr')!
    expect(within(row).getByRole('cell', { name: 'sam@example.com' })).toBeInTheDocument()
    expect(fetch).toHaveBeenNthCalledWith(
      2,
      '/api/coordinator/drivers',
      expect.objectContaining({ method: 'POST' }),
    )
  })

  it('highlights missing name and email without submitting', async () => {
    vi.mocked(fetch).mockResolvedValueOnce(Response.json([]))
    render(<DriverManagement apiBaseUrl="" />)

    await screen.findByText('No drivers yet.')
    fireEvent.change(screen.getByLabelText(/Temporary password/), { target: { value: 'temp1234' } })
    fireEvent.submit(screen.getByRole('form', { name: 'Create driver account' }))

    expect(screen.getByLabelText('Full name')).toHaveAttribute('aria-invalid', 'true')
    expect(screen.getByLabelText('Email')).toHaveAttribute('aria-invalid', 'true')
    expect(screen.getByText('Name is required.')).toBeInTheDocument()
    expect(screen.getByText('Email is required.')).toBeInTheDocument()
    expect(fetch).toHaveBeenCalledTimes(1)
  })

  it('highlights an email already in use', async () => {
    vi.mocked(fetch)
      .mockResolvedValueOnce(Response.json([]))
      .mockResolvedValueOnce(Response.json(
        { errors: { email: ['Email already in use.'] } },
        { status: 409 },
      ))
    render(<DriverManagement apiBaseUrl="" />)

    fireEvent.change(screen.getByLabelText('Full name'), { target: { value: 'Sam Driver' } })
    fireEvent.change(screen.getByLabelText('Email'), { target: { value: 'sam@example.com' } })
    fireEvent.change(screen.getByLabelText(/Temporary password/), { target: { value: 'temp1234' } })
    fireEvent.submit(screen.getByRole('form', { name: 'Create driver account' }))

    await waitFor(() => expect(screen.getByText('Email already in use.')).toBeInTheDocument())
    expect(screen.getByLabelText('Email')).toHaveAttribute('aria-invalid', 'true')
  })
})
