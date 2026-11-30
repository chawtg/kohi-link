import { useState, type FormEvent } from 'react'

type ChangeTemporaryPasswordFormProps = {
  apiBaseUrl: string
  email: string
  onCompleted: () => void
}

export default function ChangeTemporaryPasswordForm({
  apiBaseUrl,
  email,
  onCompleted,
}: ChangeTemporaryPasswordFormProps) {
  const [temporaryPassword, setTemporaryPassword] = useState('')
  const [newPassword, setNewPassword] = useState('')
  const [confirmPassword, setConfirmPassword] = useState('')
  const [error, setError] = useState('')
  const [submitting, setSubmitting] = useState(false)

  async function submitPasswordChange(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    setError('')
    if (newPassword.length < 8 || newPassword.length > 64) {
      setError('New password must be between 8 and 64 characters.')
      return
    }
    if (newPassword === temporaryPassword) {
      setError('New password must be different from the temporary password.')
      return
    }
    if (newPassword !== confirmPassword) {
      setError('New passwords do not match.')
      return
    }

    setSubmitting(true)
    try {
      const response = await fetch(`${apiBaseUrl}/api/auth/change-temporary-password`, {
        method: 'POST',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({ email, temporaryPassword, newPassword }),
      })
      if (!response.ok) {
        const problem = await response.json() as {
          errors?: Record<string, string[]>
          detail?: string
        }
        setError(problem.errors?.newPassword?.[0]
          ?? problem.detail
          ?? 'Password change could not be completed.')
        return
      }

      onCompleted()
    } catch {
      setError('Could not connect to the password service. Please try again.')
    } finally {
      setSubmitting(false)
    }
  }

  return (
    <section aria-labelledby="password-change-heading">
      <h2 id="password-change-heading">Set a new password</h2>
      <p>You must change your temporary password before continuing.</p>
      <p>{email}</p>
      <form aria-label="Change temporary password" noValidate onSubmit={submitPasswordChange}>
        <label>
          Temporary password
          <input
            autoComplete="current-password"
            name="temporaryPassword"
            required
            type="password"
            value={temporaryPassword}
            onChange={(event) => setTemporaryPassword(event.target.value)}
          />
        </label>
        <label>
          New password
          <input
            autoComplete="new-password"
            maxLength={64}
            minLength={8}
            name="newPassword"
            required
            type="password"
            value={newPassword}
            onChange={(event) => setNewPassword(event.target.value)}
          />
        </label>
        <label>
          Confirm new password
          <input
            autoComplete="new-password"
            name="confirmPassword"
            required
            type="password"
            value={confirmPassword}
            onChange={(event) => setConfirmPassword(event.target.value)}
          />
        </label>
        {error && <p className="form-error" role="alert">{error}</p>}
        <button disabled={submitting} type="submit">
          {submitting ? 'Changing password…' : 'Set new password'}
        </button>
      </form>
    </section>
  )
}
