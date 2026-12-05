import { useEffect, useState, type FormEvent } from 'react'
import Button from './ui/Button'
import EmptyState from './ui/EmptyState'

type Driver = {
  id: string
  name: string
  email: string
}

type FieldErrors = Record<string, string[]>

type DriverManagementProps = {
  apiBaseUrl: string
}

async function fetchDrivers(apiBaseUrl: string): Promise<Driver[]> {
  const response = await fetch(`${apiBaseUrl}/api/coordinator/drivers`, {
    credentials: 'include',
  })
  if (!response.ok) {
    throw new Error('Could not load drivers. Please try again.')
  }

  return await response.json() as Driver[]
}

export default function DriverManagement({ apiBaseUrl }: DriverManagementProps) {
  const [drivers, setDrivers] = useState<Driver[]>([])
  const [fields, setFields] = useState({ name: '', email: '', temporaryPassword: '' })
  const [errors, setErrors] = useState<FieldErrors>({})
  const [formError, setFormError] = useState('')
  const [loadError, setLoadError] = useState('')
  const [loading, setLoading] = useState(true)
  const [submitting, setSubmitting] = useState(false)

  async function loadDrivers() {
    setDrivers(await fetchDrivers(apiBaseUrl))
    setLoadError('')
  }

  useEffect(() => {
    let active = true
    fetchDrivers(apiBaseUrl)
      .then((accounts) => {
        if (active) setDrivers(accounts)
      })
      .catch(() => {
        if (active) setLoadError('Could not load drivers. Please try again.')
      })
      .finally(() => {
        if (active) setLoading(false)
      })
    return () => {
      active = false
    }
  }, [apiBaseUrl])

  function updateField(field: keyof typeof fields, value: string) {
    setFields((current) => ({ ...current, [field]: value }))
    setErrors((current) => {
      const remaining = { ...current }
      delete remaining[field]
      return remaining
    })
    setFormError('')
  }

  async function submitDriver(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    setErrors({})
    setFormError('')

    const validationErrors: FieldErrors = {}
    if (!fields.name.trim()) validationErrors.name = ['Name is required.']
    if (!fields.email.trim()) {
      validationErrors.email = ['Email is required.']
    } else if (!fields.email.includes('@')) {
      validationErrors.email = ['Enter a valid email address.']
    }
    if (fields.temporaryPassword.length !== 8) {
      validationErrors.temporaryPassword = ['Temporary password must be exactly 8 characters.']
    }
    if (Object.keys(validationErrors).length > 0) {
      setErrors(validationErrors)
      return
    }

    setSubmitting(true)
    try {
      const response = await fetch(`${apiBaseUrl}/api/coordinator/drivers`, {
        method: 'POST',
        credentials: 'include',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify(fields),
      })
      if (!response.ok) {
        const problem = await response.json() as {
          errors?: FieldErrors
          detail?: string
          title?: string
        }
        if (problem.errors) {
          setErrors(problem.errors)
        } else {
          setFormError(problem.detail ?? problem.title ?? 'Driver account could not be created.')
        }
        return
      }

      await loadDrivers()
      setFields({ name: '', email: '', temporaryPassword: '' })
    } catch {
      setFormError('Could not create or load the driver account. Please try again.')
    } finally {
      setSubmitting(false)
    }
  }

  return (
    <section aria-labelledby="drivers-heading">
      <h2 id="drivers-heading">Manage drivers</h2>
      <form
        aria-label="Create driver account"
        className="form-card"
        noValidate
        onSubmit={submitDriver}
      >
        <label>
          Full name
          <input
            autoComplete="name"
            name="name"
            required
            value={fields.name}
            aria-invalid={Boolean(errors.name)}
            aria-describedby={errors.name ? 'driver-name-error' : undefined}
            onChange={(event) => updateField('name', event.target.value)}
          />
        </label>
        {errors.name && <p className="field-error" id="driver-name-error">{errors.name[0]}</p>}

        <label>
          Email
          <input
            autoComplete="email"
            inputMode="email"
            name="email"
            required
            type="email"
            value={fields.email}
            aria-invalid={Boolean(errors.email)}
            aria-describedby={errors.email ? 'driver-email-error' : undefined}
            onChange={(event) => updateField('email', event.target.value)}
          />
        </label>
        {errors.email && <p className="field-error" id="driver-email-error">{errors.email[0]}</p>}

        <label>
          Temporary password (8 characters)
          <input
            autoComplete="new-password"
            maxLength={8}
            minLength={8}
            name="temporaryPassword"
            required
            type="password"
            value={fields.temporaryPassword}
            aria-invalid={Boolean(errors.temporaryPassword)}
            aria-describedby={errors.temporaryPassword ? 'temporary-password-error' : undefined}
            onChange={(event) => updateField('temporaryPassword', event.target.value)}
          />
        </label>
        {errors.temporaryPassword && (
          <p className="field-error" id="temporary-password-error">
            {errors.temporaryPassword[0]}
          </p>
        )}

        {formError && <p className="form-error" role="alert">{formError}</p>}
        <Button disabled={submitting} type="submit">
          {submitting ? 'Creating driver…' : 'Create driver'}
        </Button>
      </form>

      <h3>Driver list</h3>
      {loading && <p>Loading drivers…</p>}
      {loadError && <p className="form-error" role="alert">{loadError}</p>}
      {!loading && !loadError && drivers.length === 0 && <EmptyState message="No drivers yet." />}
      {drivers.length > 0 && (
        <div className="data-table-wrap">
          <table aria-label="Driver list" className="data-table data-table--stacked">
            <thead>
              <tr>
                <th scope="col">Name</th>
                <th scope="col">Email</th>
              </tr>
            </thead>
            <tbody>
              {drivers.map((driver) => (
                <tr key={driver.id}>
                  <td data-label="Name">{driver.name}</td>
                  <td data-label="Email">{driver.email}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}
    </section>
  )
}
