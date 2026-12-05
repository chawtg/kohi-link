import { CircleAlert, Eye, EyeOff, LoaderCircle, LockKeyhole, Mail } from 'lucide-react'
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
  const [showPassword, setShowPassword] = useState(false)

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
      <form aria-label="Sign in" className="auth-form" noValidate onSubmit={submitSignIn}>
        <div className="auth-field">
          <label htmlFor="sign-in-email">Email</label>
          <div className="auth-field__control">
            <Mail aria-hidden="true" className="auth-field__icon" size={20} />
            <input
              autoCapitalize="none"
              autoComplete="email"
              id="sign-in-email"
              inputMode="email"
              name="email"
              required
              spellCheck={false}
              type="email"
              value={email}
              onChange={(event) => setEmail(event.target.value)}
            />
          </div>
        </div>
        <div className="auth-field">
          <label htmlFor="sign-in-password">Password</label>
          <div className="auth-field__control">
            <LockKeyhole aria-hidden="true" className="auth-field__icon" size={20} />
            <input
              autoComplete="current-password"
              className="auth-field__input--with-action"
              id="sign-in-password"
              name="password"
              required
              type={showPassword ? 'text' : 'password'}
              value={password}
              onChange={(event) => setPassword(event.target.value)}
            />
            <button
              aria-controls="sign-in-password"
              aria-label="Show password"
              aria-pressed={showPassword}
              className="auth-field__toggle"
              type="button"
              onClick={() => setShowPassword((visible) => !visible)}
            >
              {showPassword
                ? <EyeOff aria-hidden="true" size={20} />
                : <Eye aria-hidden="true" size={20} />}
            </button>
          </div>
        </div>
        {error && (
          <p className="form-error" role="alert">
            <CircleAlert aria-hidden="true" size={20} />
            <span>{error}</span>
          </p>
        )}
        <button aria-busy={submitting} className="auth-submit" disabled={submitting} type="submit">
          {submitting && <LoaderCircle aria-hidden="true" className="auth-submit__spinner" size={20} />}
          {submitting ? 'Signing in…' : 'Sign in'}
        </button>
      </form>
    </section>
  )
}
