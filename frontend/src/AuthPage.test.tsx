import { fireEvent, render, screen, waitFor } from '@testing-library/react'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import App from './App'

beforeEach(() => {
  window.history.replaceState(null, '', '/sign-in')
  vi.stubGlobal('fetch', vi.fn().mockResolvedValue(new Response(null, { status: 401 })))
})

afterEach(() => {
  vi.unstubAllGlobals()
  window.history.replaceState(null, '', '/')
})

describe('sign-in page', () => {
  it('shows the headline, tagline, greeting and footer', () => {
    render(<App />)
    expect(screen.getByText('Pickups across Auckland, planned and tracked.')).toBeInTheDocument()
    expect(screen.getByText('Pickup booking and route planning for Auckland.')).toBeInTheDocument()
    expect(screen.getByText('Kia ora')).toBeInTheDocument()
    expect(screen.getByText('KohiLink · Auckland, New Zealand')).toBeInTheDocument()
  })

  it('lists each role with its description and keeps decoration hidden', () => {
    const { container } = render(<App />)
    const roles = screen.getByRole('list', { name: 'Role areas' })
    expect(roles.querySelectorAll('li')).toHaveLength(3)
    expect(container.querySelectorAll('aside svg:not([aria-hidden="true"])')).toHaveLength(0)
  })

  it('marks the active view in the segmented control and switches views', async () => {
    render(<App />)
    const switcher = screen.getByRole('navigation', { name: 'Account actions' })
    const [signIn, create] = Array.from(switcher.querySelectorAll('button'))
    expect(signIn).toHaveAttribute('aria-current', 'page')
    expect(create).not.toHaveAttribute('aria-current')

    fireEvent.click(create)
    await waitFor(() => expect(create).toHaveAttribute('aria-current', 'page'))
    expect(window.location.pathname).toBe('/register')
    expect(signIn).not.toHaveAttribute('aria-current')
  })
})
