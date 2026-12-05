import { fireEvent, render, screen } from '@testing-library/react'
import { describe, expect, it, vi } from 'vitest'
import AppShell from './AppShell'
import { navItemsByRole } from './navigation'

describe('AppShell', () => {
  it('renders customer page links and a keyboard skip link', () => {
    render(
      <AppShell
        role="Customer"
        activePath="/bookings"
        homePath="/bookings"
        pageTitle="My bookings"
        signingOut={false}
        onNavigate={vi.fn()}
        onSignOut={vi.fn()}
      >
        <p>Bookings content</p>
      </AppShell>,
    )

    expect(screen.getByRole('link', { name: 'Skip to main content' })).toHaveAttribute(
      'href',
      '#main-content',
    )
    expect(screen.getByRole('navigation', { name: 'Primary' })).toBeInTheDocument()
    expect(screen.getByRole('link', { name: 'My bookings' })).toHaveAttribute(
      'aria-current',
      'page',
    )
    expect(screen.getByRole('link', { name: 'New booking' })).toHaveAttribute(
      'href', '/bookings/new',
    )
  })

  it('keeps role navigation within the five-item limit', () => {
    expect(navItemsByRole.Customer).toHaveLength(3)
    expect(navItemsByRole.Coordinator.map(({ path }) => path)).toEqual([
      '/coordinator',
      '/coordinator/requests',
      '/coordinator/routes',
      '/coordinator/fleet',
      '/account',
    ])
    expect(navItemsByRole.Driver.map(({ path }) => path)).toEqual(['/driver', '/account'])
  })

  it('opens the coordinator navigation drawer on request', () => {
    render(
      <AppShell
        role="Coordinator"
        activePath="/coordinator"
        homePath="/coordinator"
        pageTitle="Today"
        signingOut={false}
        onNavigate={vi.fn()}
        onSignOut={vi.fn()}
      >
        <p>Dashboard content</p>
      </AppShell>,
    )

    const menuButton = screen.getByRole('button', { name: 'Menu' })
    expect(menuButton).toHaveAttribute('aria-expanded', 'false')
    fireEvent.click(menuButton)
    expect(screen.getByRole('button', { name: 'Close menu' })).toHaveAttribute(
      'aria-expanded',
      'true',
    )
    expect(screen.getByRole('link', { name: 'Today' })).toHaveAttribute(
      'href',
      '/coordinator',
    )
  })

  it('shows the driver route and account tabs', () => {
    render(
      <AppShell
        role="Driver"
        activePath="/driver"
        homePath="/driver"
        pageTitle="Today's route"
        signingOut={false}
        onNavigate={vi.fn()}
        onSignOut={vi.fn()}
      >
        <p>Route content</p>
      </AppShell>,
    )

    const navigation = screen.getByRole('navigation', { name: 'Primary' })
    expect(navigation).toHaveTextContent("Today's route")
    expect(navigation).toHaveTextContent('Account')
  })

  it('navigates through the callback without a full page load', () => {
    const onNavigate = vi.fn()
    render(
      <AppShell
        role="Customer"
        activePath="/bookings"
        homePath="/bookings"
        pageTitle="My bookings"
        signingOut={false}
        onNavigate={onNavigate}
        onSignOut={vi.fn()}
      >
        <p>Bookings content</p>
      </AppShell>,
    )

    fireEvent.click(screen.getByRole('link', { name: 'New booking' }))
    expect(onNavigate).toHaveBeenCalledWith('/bookings/new')
  })
})
