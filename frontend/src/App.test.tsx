import { fireEvent, render, screen, waitFor } from '@testing-library/react'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import App from './App'

beforeEach(() => {
  window.history.replaceState(null, '', '/')
  vi.stubGlobal('fetch', vi.fn().mockResolvedValue(new Response(null, { status: 401 })))
})

afterEach(() => {
  vi.unstubAllGlobals()
  window.history.replaceState(null, '', '/')
})

describe('App', () => {
  it('shows the product name', () => {
    render(<App />)
    expect(screen.getByRole('heading', { name: 'KohiLink' })).toBeInTheDocument()
  })

  it('lists the three role areas', () => {
    render(<App />)
    expect(screen.getByText('Customer')).toBeInTheDocument()
    expect(screen.getByText('Coordinator')).toBeInTheDocument()
    expect(screen.getByText('Driver')).toBeInTheDocument()
  })

  it('redirects an unauthenticated visitor from a protected path to sign-in', async () => {
    window.history.replaceState(null, '', '/coordinator')

    render(<App />)

    await waitFor(() => expect(window.location.pathname).toBe('/sign-in'))
    expect(screen.getByRole('heading', { name: 'Sign in' })).toBeInTheDocument()
  })

  it('keeps registration accessible without a signed-in session', async () => {
    window.history.replaceState(null, '', '/register')

    render(<App />)

    expect(await screen.findByRole('heading', { name: 'Create a customer account' })).toBeInTheDocument()
    expect(window.location.pathname).toBe('/register')
  })

  it('requires a new password before showing a first-time driver route', async () => {
    vi.stubGlobal('fetch', vi.fn()
      .mockResolvedValueOnce(new Response(null, { status: 401 }))
      .mockResolvedValueOnce(Response.json({ role: 'Driver', mustChangePassword: true }))
      .mockResolvedValueOnce(new Response(null, { status: 204 })))
    render(<App />)

    fireEvent.change(screen.getByRole('textbox', { name: 'Email' }), {
      target: { value: 'sam@example.com' },
    })
    fireEvent.change(screen.getByLabelText('Password'), { target: { value: 'temp1234' } })
    fireEvent.submit(screen.getByRole('form', { name: 'Sign in' }))

    expect(await screen.findByRole('heading', { name: 'Set a new password' })).toBeInTheDocument()
    expect(screen.queryByRole('heading', { name: "Today's route" })).not.toBeInTheDocument()

    fireEvent.change(screen.getByLabelText('Temporary password'), { target: { value: 'temp1234' } })
    fireEvent.change(screen.getByLabelText('New password'), { target: { value: 'new-password-123' } })
    fireEvent.change(screen.getByLabelText('Confirm new password'), {
      target: { value: 'new-password-123' },
    })
    fireEvent.submit(screen.getByRole('form', { name: 'Change temporary password' }))

    await waitFor(() =>
      expect(screen.getByText('Password changed. Sign in with your new password.')).toBeInTheDocument())
    expect(fetch).toHaveBeenLastCalledWith(
      '/api/auth/change-temporary-password',
      expect.objectContaining({ method: 'POST' }),
    )
  })

  it('shows the booking form to a signed-in customer', async () => {
    vi.stubGlobal('fetch', vi.fn()
      .mockResolvedValueOnce(Response.json({ role: 'Customer' }))
      .mockResolvedValueOnce(Response.json([])))
    render(<App />)

    expect(await screen.findByRole('heading', { name: 'Book a pickup' })).toBeInTheDocument()
    expect(await screen.findByRole('heading', { name: 'My bookings' })).toBeInTheDocument()
    expect(screen.getAllByRole('heading', { name: 'Book a pickup' })).toHaveLength(1)
  })

  it('shows the route dashboard to a signed-in coordinator', async () => {
    vi.stubGlobal('fetch', vi.fn((input: RequestInfo | URL) => {
      const url = String(input)
      if (url.endsWith('/api/auth/me')) {
        return Promise.resolve(Response.json({ role: 'Coordinator' }))
      }
      if (url.includes('/api/coordinator/routes?date=')) {
        return Promise.resolve(Response.json([]))
      }
      return Promise.resolve(new Response(null, { status: 401 }))
    }))
    render(<App />)

    expect(await screen.findByRole('heading', { name: 'Today’s routes' })).toBeInTheDocument()
    expect(await screen.findByText('No routes today')).toBeInTheDocument()
  })
})
