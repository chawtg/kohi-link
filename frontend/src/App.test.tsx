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
    expect(new URLSearchParams(window.location.search).get('returnTo')).toBe('/coordinator')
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

    expect(await screen.findByRole('heading', { name: 'My bookings', level: 1 }))
      .toBeInTheDocument()
    expect(screen.queryByRole('heading', { name: 'Book a pickup' })).not.toBeInTheDocument()

    fireEvent.click(screen.getByRole('link', { name: 'New booking' }))
    expect(await screen.findByRole('heading', { name: 'New booking', level: 1 }))
      .toBeInTheDocument()
    expect(await screen.findByRole('heading', { name: 'Book a pickup' })).toBeInTheDocument()
    expect(window.location.pathname).toBe('/bookings/new')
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

  it('returns to the requested page after sign-in', async () => {
    window.history.replaceState(
      null,
      '',
      '/sign-in?returnTo=%2Fcoordinator%2Frequests%3Fstatus%3DRequested',
    )
    vi.stubGlobal('fetch', vi.fn((input: RequestInfo | URL) => {
      const url = String(input)
      if (url.endsWith('/api/auth/me')) return Promise.resolve(new Response(null, { status: 401 }))
      if (url.endsWith('/api/auth/login')) {
        return Promise.resolve(Response.json({ role: 'Coordinator' }))
      }
      return Promise.resolve(new Response(null, { status: 404 }))
    }))
    render(<App />)

    fireEvent.change(screen.getByRole('textbox', { name: 'Email' }), {
      target: { value: 'coordinator@example.com' },
    })
    fireEvent.change(screen.getByLabelText('Password'), { target: { value: 'password' } })
    fireEvent.submit(screen.getByRole('form', { name: 'Sign in' }))

    expect(await screen.findByRole('heading', { name: 'Requests', level: 1 }))
      .toBeInTheDocument()
    expect(window.location.pathname).toBe('/coordinator/requests')
    expect(window.location.search).toBe('?status=Requested')
  })

  const pageRoutes = [
    { role: 'Customer', path: '/bookings', title: 'My bookings' },
    { role: 'Customer', path: '/bookings/new', title: 'New booking' },
    { role: 'Coordinator', path: '/coordinator', title: 'Today' },
    { role: 'Coordinator', path: '/coordinator/requests', title: 'Requests' },
    { role: 'Coordinator', path: '/coordinator/routes', title: 'Routes' },
    { role: 'Coordinator', path: '/coordinator/fleet', title: 'Fleet and shifts' },
    { role: 'Driver', path: '/driver', title: "Today's route" },
    { role: 'Driver', path: '/driver/stops/stop-1', title: 'Stop details' },
  ] as const

  it.each(pageRoutes)('$role can open $path', async ({ role, path, title }) => {
    window.history.replaceState(null, '', path)
    vi.stubGlobal('fetch', vi.fn((input: RequestInfo | URL) => {
      const url = String(input)
      if (url.endsWith('/api/auth/me')) return Promise.resolve(Response.json({ role }))
      return Promise.resolve(new Response(null, { status: 404 }))
    }))

    render(<App />)

    expect(await screen.findByRole('heading', { name: title, level: 1 })).toBeInTheDocument()
    expect(window.location.pathname).toBe(path)
  })

  it.each(pageRoutes.flatMap((page) =>
    (['Customer', 'Coordinator', 'Driver'] as const)
      .filter((role) => role !== page.role)
      .map((role) => ({ ...page, role })),
  ))('$role is blocked from $path', async ({ role, path }) => {
    window.history.replaceState(null, '', path)
    vi.stubGlobal('fetch', vi.fn((input: RequestInfo | URL) => {
      const url = String(input)
      if (url.endsWith('/api/auth/me')) return Promise.resolve(Response.json({ role }))
      return Promise.resolve(new Response(null, { status: 404 }))
    }))

    render(<App />)

    expect(await screen.findByRole('alert')).toHaveTextContent("You don't have access to this page.")
  })

  it.each(['Customer', 'Coordinator', 'Driver'] as const)(
    '%s can open the shared account page',
    async (role) => {
      window.history.replaceState(null, '', '/account')
      vi.stubGlobal('fetch', vi.fn((input: RequestInfo | URL) => {
        const url = String(input)
        if (url.endsWith('/api/auth/me')) return Promise.resolve(Response.json({ role }))
        return Promise.resolve(new Response(null, { status: 404 }))
      }))

      render(<App />)

      expect(await screen.findByRole('heading', { name: 'Account', level: 1 }))
        .toBeInTheDocument()
      expect(screen.getByText(`Signed in as a ${role.toLowerCase()}.`)).toBeInTheDocument()
      expect(screen.queryByRole('link', { name: 'Account' })).not.toBeInTheDocument()

      fireEvent.click(screen.getByText(role, { selector: 'strong' }))
      const signOutButton = screen.getByRole('button', { name: 'Sign out from account menu' })
      expect(screen.getAllByRole('button', { name: 'Sign out from account menu' })).toHaveLength(1)
      fireEvent.click(signOutButton)

      await waitFor(() => expect(window.location.pathname).toBe('/sign-in'))
      expect(fetch).toHaveBeenCalledWith(
        '/api/auth/logout',
        expect.objectContaining({ method: 'POST', credentials: 'include' }),
      )
    },
  )
})
