import { useEffect, useState } from 'react'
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
  const [signingOut, setSigningOut] = useState(false)
  const [view, setView] = useState<'sign-in' | 'register'>('sign-in')

  useEffect(() => {
    let active = true
    fetch(`${apiBaseUrl}/api/auth/me`, { credentials: 'include' })
      .then(async (response) => {
        if (!response.ok) return
        const session = await response.json() as { role: string }
        if (active) setRole(session.role)
      })
      .catch(() => undefined)
    return () => {
      active = false
    }
  }, [])

  async function signOut() {
    setSigningOut(true)
    try {
      await fetch(`${apiBaseUrl}/api/auth/logout`, {
        method: 'POST',
        credentials: 'include',
      })
    } finally {
      setRole(null)
      setView('sign-in')
      setSigningOut(false)
    }
  }

  if (role) {
    return (
      <main>
        <h1>KohiLink</h1>
        <h2>{roleHome(role)}</h2>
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
        <button type="button" onClick={() => setView('sign-in')}>Sign in</button>
        <button type="button" onClick={() => setView('register')}>Create account</button>
      </nav>
      {view === 'sign-in'
        ? <SignInForm apiBaseUrl={apiBaseUrl} onSignedIn={setRole} />
        : <RegistrationForm />}
    </main>
  )
}
