import { lazy, Suspense, useCallback, useEffect, useState } from 'react'
import ChangeTemporaryPasswordForm from './ChangeTemporaryPasswordForm'
import RegistrationForm from './RegistrationForm'
import SignInForm from './SignInForm'
import AppShell, { type AppRole } from './ui/AppShell'
import AuthBrandPanel from './ui/AuthBrandPanel'
import { MapPinRouteIllustration, ParcelIllustration } from './ui/Illustrations'
import MessagePanel from './ui/MessagePanel'
import SkeletonRows from './ui/SkeletonRows'
import SkipLink from './ui/SkipLink'
import SuccessNotice from './ui/SuccessNotice'

const CustomerBookingForm = lazy(() => import('./CustomerBookingForm'))
const CustomerBookings = lazy(() => import('./CustomerBookings'))
const CoordinatorBookings = lazy(() => import('./CoordinatorBookings'))
const CoordinatorDashboard = lazy(() => import('./CoordinatorDashboard'))
const RouteManagement = lazy(() => import('./RouteManagement'))
const DriverRoute = lazy(() => import('./DriverRoute'))
const CoordinatorFleet = lazy(() => import('./CoordinatorFleet'))

const areas = [
  { name: 'Customer', description: 'Book, track, cancel and reschedule pickups' },
  { name: 'Coordinator', description: 'Review requests, manage the fleet, plan and approve routes' },
  { name: 'Driver', description: 'See today\u2019s route, update stops and capture proof of pickup' },
]

const apiBaseUrl = import.meta.env.VITE_API_BASE_URL ?? ''

type RolePage = {
  path: string
  title: string
  section: 'bookings' | 'new-booking' | 'today' | 'requests' | 'routes' | 'fleet' | 'stop' | 'account'
  stopId?: string
}

const homePaths: Record<AppRole, string> = {
  Customer: '/bookings',
  Coordinator: '/coordinator',
  Driver: '/driver',
}

function isAppRole(role: string): role is AppRole {
  return role === 'Customer' || role === 'Coordinator' || role === 'Driver'
}

function currentPath(location: string): string {
  return new URL(location, window.location.origin).pathname
}

function returnToPath(location: string): string | null {
  const returnTo = new URL(location, window.location.origin).searchParams.get('returnTo')
  return returnTo?.startsWith('/') && !returnTo.startsWith('//') ? returnTo : null
}

function requiredRoleForPath(path: string): AppRole | null {
  if (
    path === '/customer'
    || path === '/bookings'
    || path.startsWith('/bookings/')
  ) return 'Customer'
  if (path === '/coordinator' || path.startsWith('/coordinator/')) return 'Coordinator'
  if (path === '/driver' || path.startsWith('/driver/')) return 'Driver'
  return null
}

function legacyPathFromHash(role: AppRole, hash: string): string | null {
  const legacyPaths: Record<AppRole, Record<string, string>> = {
    Customer: {
      '#my-bookings': '/bookings',
      '#book-a-pickup': '/bookings/new',
      '#account': '/account',
    },
    Coordinator: {
      '#today': '/coordinator',
      '#requests': '/coordinator/requests',
      '#routes': '/coordinator/routes',
      '#fleet': '/coordinator/fleet',
      '#account': '/account',
    },
    Driver: {
      '#today': '/driver',
      '#account': '/account',
    },
  }
  return legacyPaths[role][hash] ?? null
}

function resolvePage(role: AppRole, path: string): RolePage | null {
  if (path === '/') path = homePaths[role]
  if (path === '/customer') path = '/bookings'

  if (path === '/account') {
    return { path, title: 'Account', section: 'account' }
  }

  if (role === 'Customer') {
    if (path === '/bookings') return { path, title: 'My bookings', section: 'bookings' }
    if (path === '/bookings/new') return { path, title: 'New booking', section: 'new-booking' }
  }

  if (role === 'Coordinator') {
    if (path === '/coordinator') return { path, title: 'Today', section: 'today' }
    if (path === '/coordinator/requests') {
      return { path, title: 'Requests', section: 'requests' }
    }
    if (path === '/coordinator/routes') return { path, title: 'Routes', section: 'routes' }
    if (path === '/coordinator/fleet') return { path, title: 'Fleet and shifts', section: 'fleet' }
  }

  if (role === 'Driver') {
    if (path === '/driver') return { path, title: "Today's route", section: 'today' }
    const stopMatch = path.match(/^\/driver\/stops\/([^/]+)$/)
    if (stopMatch) {
      return {
        path: '/driver',
        title: 'Stop details',
        section: 'stop',
        stopId: decodeURIComponent(stopMatch[1]),
      }
    }
  }

  return null
}

export default function App() {
  const [role, setRole] = useState<string | null>(null)
  const [sessionChecked, setSessionChecked] = useState(false)
  const [signingOut, setSigningOut] = useState(false)
  const [mustChangePassword, setMustChangePassword] = useState(false)
  const [pendingEmail, setPendingEmail] = useState('')
  const [passwordChanged, setPasswordChanged] = useState(false)
  const [accountName, setAccountName] = useState('')
  const [location, setLocation] = useState(
    () => `${window.location.pathname}${window.location.search}${window.location.hash}`,
  )

  const navigate = useCallback((path: string, replace = false) => {
    if (replace) window.history.replaceState(null, '', path)
    else window.history.pushState(null, '', path)
    setLocation(`${window.location.pathname}${window.location.search}${window.location.hash}`)
  }, [])

  useEffect(() => {
    let active = true
    fetch(`${apiBaseUrl}/api/auth/me`, { credentials: 'include' })
      .then(async (response) => {
        if (!response.ok) return
        const session = await response.json() as { role: string; name?: string; email?: string }
        if (active) setRole(session.role)
        if (active) setAccountName(session.name ?? session.email ?? '')
      })
      .catch(() => undefined)
      .finally(() => {
        if (active) setSessionChecked(true)
      })
    return () => {
      active = false
    }
  }, [])

  useEffect(() => {
    function syncLocation() {
      setLocation(`${window.location.pathname}${window.location.search}${window.location.hash}`)
    }

    window.addEventListener('popstate', syncLocation)
    return () => window.removeEventListener('popstate', syncLocation)
  }, [])

  useEffect(() => {
    if (!sessionChecked) return
    const currentLocation =
      `${window.location.pathname}${window.location.search}${window.location.hash}`
    if (currentLocation !== location) return

    const path = currentPath(location)

    if (!role) {
      if (path === '/sign-in' || path === '/register') return
      const requestedUrl = new URL(location, window.location.origin)
      const requestedPath = `${path}${requestedUrl.search}${requestedUrl.hash}`
      window.history.replaceState(
        null,
        '',
        `/sign-in?returnTo=${encodeURIComponent(requestedPath)}`,
      )
      return
    }

    if (isAppRole(role) && (path === '/sign-in' || path === '/register' || path === '/')) {
      const legacyPath = path === '/'
        ? legacyPathFromHash(role, new URL(location, window.location.origin).hash)
        : null
      window.history.replaceState(null, '', legacyPath ?? homePaths[role])
    }
  }, [location, role, sessionChecked])

  function navigateToView(nextView: 'sign-in' | 'register') {
    const query = returnToPath(window.location.href)
    const path = nextView === 'register' ? '/register' : '/sign-in'
    navigate(query ? `${path}?returnTo=${encodeURIComponent(query)}` : path)
  }

  async function signOut() {
    setSigningOut(true)
    try {
      await fetch(`${apiBaseUrl}/api/auth/logout`, {
        method: 'POST',
        credentials: 'include',
      })
    } finally {
      setRole(null)
      navigate('/sign-in', true)
      setSigningOut(false)
    }
  }

  if (mustChangePassword) {
    return (
      <>
        <SkipLink />
        <main id="main-content">
          <h1>KohiLink</h1>
          <ChangeTemporaryPasswordForm
            apiBaseUrl={apiBaseUrl}
            email={pendingEmail}
            onCompleted={() => {
              setMustChangePassword(false)
              setPasswordChanged(true)
              navigate('/sign-in', true)
            }}
          />
        </main>
      </>
    )
  }

  if (role && isAppRole(role)) {
    const pathInLocation = currentPath(location)
    const path = pathInLocation === '/sign-in' || pathInLocation === '/register'
      ? homePaths[role]
      : pathInLocation === '/'
        ? legacyPathFromHash(
          role,
          new URL(location, window.location.origin).hash,
        ) ?? homePaths[role]
      : pathInLocation
    const requiredRole = requiredRoleForPath(path)
    const page = resolvePage(role, path)
    const homePath = homePaths[role]

    if (requiredRole && requiredRole !== role) {
      return (
        <AppShell
          role={role}
          accountName={accountName}
          activePath={homePath}
          homePath={homePath}
          pageTitle="Access denied"
          signingOut={signingOut}
          onNavigate={navigate}
          onSignOut={() => void signOut()}
        >
          <MessagePanel illustration={<ParcelIllustration />}>
            <p role="alert">You don't have access to this page.</p>
            <a href={homePath} onClick={(event) => {
            event.preventDefault()
            navigate(homePath)
          }}>
            Go to your home page
          </a>
          </MessagePanel>
        </AppShell>
      )
    }

    if (!page) {
      return (
        <AppShell
          role={role}
          accountName={accountName}
          activePath={homePath}
          homePath={homePath}
          pageTitle="Page not found"
          signingOut={signingOut}
          onNavigate={navigate}
          onSignOut={() => void signOut()}
        >
          <MessagePanel illustration={<MapPinRouteIllustration />}>
            <p>This page could not be found.</p>
            <a href={homePath} onClick={(event) => {
            event.preventDefault()
            navigate(homePath)
          }}>
            Go to your home page
          </a>
          </MessagePanel>
        </AppShell>
      )
    }

    return (
      <AppShell
        role={role}
        accountName={accountName}
        activePath={page.path}
        homePath={homePath}
        pageTitle={page.title}
        showAccountPage={page.section === 'account'}
        signingOut={signingOut}
        onNavigate={navigate}
        onSignOut={() => void signOut()}
      >
        <Suspense fallback={<SkeletonRows label="Loading page…" />}>
          {page.section === 'bookings' && <CustomerBookings apiBaseUrl={apiBaseUrl} />}
          {page.section === 'new-booking' && <CustomerBookingForm apiBaseUrl={apiBaseUrl} />}
          {page.section === 'today' && role === 'Coordinator' && (
            <CoordinatorDashboard apiBaseUrl={apiBaseUrl} />
          )}
          {page.section === 'requests' && role === 'Coordinator' && (
            <CoordinatorBookings apiBaseUrl={apiBaseUrl} />
          )}
          {page.section === 'routes' && role === 'Coordinator' && (
            <RouteManagement apiBaseUrl={apiBaseUrl} />
          )}
          {page.section === 'fleet' && role === 'Coordinator' && (
            <CoordinatorFleet apiBaseUrl={apiBaseUrl} />
          )}
          {(page.section === 'today' || page.section === 'stop') && role === 'Driver' && (
            <DriverRoute apiBaseUrl={apiBaseUrl} stopId={page.stopId} />
          )}
        </Suspense>
      </AppShell>
    )
  }

  if (role) {
    return (
      <>
        <SkipLink />
        <main id="main-content">
          <h1>KohiLink</h1>
          <button disabled={signingOut} type="button" onClick={() => void signOut()}>
            {signingOut ? 'Signing out…' : 'Sign out'}
          </button>
        </main>
      </>
    )
  }

  const view = currentPath(location) === '/register' ? 'register' : 'sign-in'

  return (
    <>
      <SkipLink />
      <main id="main-content" className="public-shell">
        <div className="auth-layout">
          <AuthBrandPanel areas={areas} />
          <div className="auth-form-panel">
            <div className="auth-form-panel__inner">
            <nav aria-label="Account actions" className="auth-switch">
              <button
                aria-current={view === 'sign-in' ? 'page' : undefined}
                type="button"
                onClick={() => navigateToView('sign-in')}
              >
                Sign in
              </button>
              <button
                aria-current={view === 'register' ? 'page' : undefined}
                type="button"
                onClick={() => navigateToView('register')}
              >
                Create account
              </button>
            </nav>
            <p className="auth-greeting">Kia ora</p>
              {passwordChanged && (
                <SuccessNotice>
                  Password changed. Sign in with your new password.
                </SuccessNotice>
              )}
              {view === 'sign-in'
                ? (
                  <SignInForm
                    apiBaseUrl={apiBaseUrl}
                    onSignedIn={(signedInRole, needsPasswordChange, email) => {
                      setPasswordChanged(false)
                      setAccountName(email)
                      if (needsPasswordChange) {
                        setPendingEmail(email)
                        setMustChangePassword(true)
                        navigate('/change-password', true)
                        return
                      }
                      setRole(signedInRole)
                      navigate(
                        returnToPath(window.location.href)
                          ?? (isAppRole(signedInRole) ? homePaths[signedInRole] : '/sign-in'),
                        true,
                      )
                    }}
                  />
                )
                : <RegistrationForm />}
            </div>
            <p className="auth-form-panel__footer">KohiLink · Auckland, New Zealand</p>
          </div>
        </div>
      </main>
    </>
  )
}
