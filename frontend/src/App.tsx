import { useEffect, useState } from 'react'
import ChangeTemporaryPasswordForm from './ChangeTemporaryPasswordForm'
import CustomerBookingForm from './CustomerBookingForm'
import CustomerBookings from './CustomerBookings'
import CoordinatorBookings from './CoordinatorBookings'
import CoordinatorDashboard from './CoordinatorDashboard'
import RouteManagement from './RouteManagement'
import DriverRoute from './DriverRoute'
import DriverManagement from './DriverManagement'
import VehicleManagement from './VehicleManagement'
import DriverShiftManagement from './DriverShiftManagement'
import RegistrationForm from './RegistrationForm'
import SignInForm from './SignInForm'

const areas = [
  { name: 'Customer', description: 'Book, track, cancel and reschedule pickups' },
  { name: 'Coordinator', description: 'Review requests, manage the fleet, plan and approve routes' },
  { name: 'Driver', description: 'See today\u2019s route, update stops and capture proof of pickup' },
]

const apiBaseUrl = import.meta.env.VITE_API_BASE_URL ?? ''

function roleHome(role: string) {
  if (role === 'Customer') return 'My bookings'
  if (role === 'Driver') return 'Today\'s route'
  if (role === 'Coordinator') return 'Pickup requests'
  return 'Account'
}

export default function App() {
  const [role, setRole] = useState<string | null>(null)
  const [sessionChecked, setSessionChecked] = useState(false)
  const [signingOut, setSigningOut] = useState(false)
  const [mustChangePassword, setMustChangePassword] = useState(false)
  const [pendingEmail, setPendingEmail] = useState('')
  const [passwordChanged, setPasswordChanged] = useState(false)
  const [view, setView] = useState<'sign-in' | 'register'>(
    window.location.pathname === '/register' ? 'register' : 'sign-in',
  )

  useEffect(() => {
    let active = true
    fetch(`${apiBaseUrl}/api/auth/me`, { credentials: 'include' })
      .then(async (response) => {
        if (!response.ok) return
        const session = await response.json() as { role: string }
        if (active) setRole(session.role)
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
    const publicPaths = ['/sign-in', '/register']
    if (sessionChecked && !role && !publicPaths.includes(window.location.pathname)) {
      window.history.replaceState(null, '', '/sign-in')
    }
  }, [role, sessionChecked])

  useEffect(() => {
    function syncViewWithPath() {
      setView(window.location.pathname === '/register' ? 'register' : 'sign-in')
    }

    window.addEventListener('popstate', syncViewWithPath)
    return () => window.removeEventListener('popstate', syncViewWithPath)
  }, [])

  function navigateToView(nextView: 'sign-in' | 'register') {
    const path = nextView === 'register' ? '/register' : '/sign-in'
    window.history.pushState(null, '', path)
    setView(nextView)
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
      window.history.replaceState(null, '', '/sign-in')
      setView('sign-in')
      setSigningOut(false)
    }
  }

  if (mustChangePassword) {
    return (
      <main>
        <h1>KohiLink</h1>
        <ChangeTemporaryPasswordForm
          apiBaseUrl={apiBaseUrl}
          email={pendingEmail}
          onCompleted={() => {
            setMustChangePassword(false)
            setPasswordChanged(true)
            window.history.replaceState(null, '', '/sign-in')
            setView('sign-in')
          }}
        />
      </main>
    )
  }

  if (role) {
    return (
      <main>
        <h1>KohiLink</h1>
        {role !== 'Customer' && <h2>{roleHome(role)}</h2>}
        {role === 'Customer' && (
          <>
            <CustomerBookings apiBaseUrl={apiBaseUrl} />
            <CustomerBookingForm apiBaseUrl={apiBaseUrl} />
          </>
        )}
        {role === 'Coordinator' && (
          <>
            <CoordinatorDashboard apiBaseUrl={apiBaseUrl} />
            <CoordinatorBookings apiBaseUrl={apiBaseUrl} />
            <RouteManagement apiBaseUrl={apiBaseUrl} />
            <DriverManagement apiBaseUrl={apiBaseUrl} />
            <VehicleManagement apiBaseUrl={apiBaseUrl} />
            <DriverShiftManagement apiBaseUrl={apiBaseUrl} />
          </>
        )}
        {role === 'Driver' && <DriverRoute apiBaseUrl={apiBaseUrl} />}
        <button disabled={signingOut} type="button" onClick={signOut}>
          {signingOut ? 'Signing out…' : 'Sign out'}
        </button>
      </main>
    )
  }

  return (
    <main>
      <h1>KohiLink</h1>
      <p>Pickup booking and route planning for Auckland.</p>
      <ul>
        {areas.map((area) => (
          <li key={area.name}>
            <strong>{area.name}</strong>: {area.description}
          </li>
        ))}
      </ul>
      <nav aria-label="Account actions">
        <button type="button" onClick={() => navigateToView('sign-in')}>Sign in</button>
        <button type="button" onClick={() => navigateToView('register')}>Create account</button>
      </nav>
      {passwordChanged && (
        <p className="form-success" role="status">
          Password changed. Sign in with your new password.
        </p>
      )}
      {view === 'sign-in'
        ? (
          <SignInForm
            apiBaseUrl={apiBaseUrl}
            onSignedIn={(signedInRole, needsPasswordChange, email) => {
              setPasswordChanged(false)
              if (needsPasswordChange) {
                setPendingEmail(email)
                setMustChangePassword(true)
                window.history.replaceState(null, '', '/change-password')
                return
              }
              setRole(signedInRole)
            }}
          />
        )
        : <RegistrationForm />}
    </main>
  )
}
