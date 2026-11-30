import { useState, type FormEvent } from 'react'

type SignInFormProps = {
  apiBaseUrl: string
  onSignedIn: (role: string, mustChangePassword: boolean, email: string) => void
}

export default function SignInForm({ apiBaseUrl, onSignedIn }: SignInFormProps) {
  const [email, setEmail] = useState('')
  const [password, setPassword] = useState('')
  const [error, setError] = useState('')
  const [submitting, setSubmitting] = useState(false)

  async function submitSignIn(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    setError('')
    setSubmitting(true)

    try {
      const response = await fetch(`${apiBaseUrl}/api/auth/login`, {
        method: 'POST',
        credentials: 'include',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({ email, password }),
      })

      if (response.ok) {
        const session = await response.json() as { role: string; mustChangePassword?: boolean }
        onSignedIn(session.role, session.mustChangePassword ?? false, email)
        return
      }

      const problem = await response.json() as { detail?: string }
      setError(problem.detail ?? 'Email or password is incorrect')
    } catch {
      setError('Could not connect to the sign-in service. Please try again.')
    } finally {
      setSubmitting(false)
    }
  }

  return (
    <section aria-labelledby="sign-in-heading">
      <h2 id="sign-in-heading">Sign in</h2>
      <form aria-label="Sign in" noValidate onSubmit={submitSignIn}>
        <label>
          Email
          <input
            autoComplete="email"
            inputMode="email"
            name="email"
            required
            type="email"
            value={email}
            onChange={(event) => setEmail(event.target.value)}
          />
        </label>
        <label>
          Password
          <input
            autoComplete="current-password"
            name="password"
            required
            type="password"
            value={password}
            onChange={(event) => setPassword(event.target.value)}
          />
        </label>
        {error && <p className="form-error" role="alert">{error}</p>}
        <button disabled={submitting} type="submit">
          {submitting ? 'Signing in…' : 'Sign in'}
        </button>
      </form>
    </section>
  )
}
