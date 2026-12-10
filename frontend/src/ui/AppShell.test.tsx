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
    const navigation = screen.getByRole('navigation', { name: 'Primary' })
    expect(navigation).toBeInTheDocument()
    expect(screen.getByRole('link', { name: 'My bookings' })).toHaveAttribute(
      'aria-current',
      'page',
    )
    expect(screen.getByRole('link', { name: 'New booking' })).toHaveAttribute(
      'href', '/bookings/new',
    )
    expect(screen.getByRole('main')).toHaveClass('app-shell__main--wide')
    const header = navigation.closest('.app-shell__header')
    const accountMenu = header?.querySelector('.app-shell__account-menu')
    expect(header).not.toBeNull()
    expect(accountMenu).not.toBeNull()
    const headerChildren = Array.from(header?.children ?? [])
    const navigationIndex = headerChildren.indexOf(navigation)
    const accountMenuIndex = headerChildren.findIndex((child) => child === accountMenu)
    expect(accountMenuIndex).toBeGreaterThan(navigationIndex)

    const profileTrigger = screen.getByText('Customer', { selector: 'strong' }).closest('summary')
    profileTrigger?.focus()
    expect(profileTrigger).toHaveFocus()
  })

  it('keeps role navigation within the five-item limit', () => {
    expect(navItemsByRole.Customer).toHaveLength(2)
    expect(navItemsByRole.Customer.map(({ path }) => path)).toEqual([
      '/bookings',
      '/bookings/new',
    ])
    expect(navItemsByRole.Coordinator.map(({ path }) => path)).toEqual([
      '/coordinator',
      '/coordinator/requests',
      '/coordinator/routes',
      '/coordinator/fleet',
    ])
    expect(navItemsByRole.Driver.map(({ path }) => path)).toEqual(['/driver'])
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

  it('shows the driver route tab without an Account tab', () => {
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
    expect(screen.queryByRole('link', { name: 'Account' })).not.toBeInTheDocument()
  })

  it.each(['Customer', 'Coordinator', 'Driver'] as const)(
    '%s has one sign-out control in the account menu',
    (role) => {
      const onSignOut = vi.fn()
      render(
        <AppShell
          role={role}
          activePath="/account"
          homePath="/"
          pageTitle="Account"
          showAccountPage
          signingOut={false}
          onNavigate={vi.fn()}
          onSignOut={onSignOut}
        >
          <p>Account content</p>
        </AppShell>,
      )

      expect(screen.getByText(`Signed in as a ${role.toLowerCase()}.`)).toBeInTheDocument()
      expect(screen.queryByRole('link', { name: 'Account' })).not.toBeInTheDocument()

      fireEvent.click(screen.getByText(role, { selector: 'strong' }))

      const signOutButton = screen.getByRole('button', { name: 'Sign out from account menu' })
      expect(screen.getAllByRole('button', { name: 'Sign out from account menu' })).toHaveLength(1)
      fireEvent.click(signOutButton)
      expect(onSignOut).toHaveBeenCalledOnce()
    },
  )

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
