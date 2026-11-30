import { render, screen, waitFor } from '@testing-library/react'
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
})
