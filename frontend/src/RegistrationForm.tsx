import { useState, type FormEvent } from 'react'
import SuccessNotice from './ui/SuccessNotice'

type RegistrationErrors = Record<string, string[]>

type RegistrationFields = {
  name: string
  email: string
  phoneNumber: string
  password: string
}

const emptyFields: RegistrationFields = {
  name: '',
  email: '',
  phoneNumber: '',
  password: '',
}

const apiBaseUrl = import.meta.env.VITE_API_BASE_URL ?? ''

export default function RegistrationForm() {
  const [fields, setFields] = useState(emptyFields)
  const [errors, setErrors] = useState<RegistrationErrors>({})
  const [formError, setFormError] = useState('')
  const [success, setSuccess] = useState('')
  const [submitting, setSubmitting] = useState(false)

  function updateField(field: keyof RegistrationFields, value: string) {
    setFields((current) => ({ ...current, [field]: value }))
    setErrors((current) => {
      const remaining = { ...current }
      delete remaining[field]
      return remaining
    })
    setFormError('')
    setSuccess('')
  }

  async function submitRegistration(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    setErrors({})
    setFormError('')
    setSuccess('')

    const validationErrors: RegistrationErrors = {}
    if (!fields.email.includes('@')) {
      validationErrors.email = ['Enter a valid email address.']
    }
    if (fields.password.length < 8) {
      validationErrors.password = ['Password must be at least 8 characters.']
    } else if (fields.password.length > 64) {
      validationErrors.password = ['Password must be no more than 64 characters.']
    }

    if (Object.keys(validationErrors).length > 0) {
      setErrors(validationErrors)
      return
    }

    setSubmitting(true)
    try {
      const response = await fetch(`${apiBaseUrl}/api/auth/register`, {
        method: 'POST',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify(fields),
      })

      if (response.ok) {
        setSuccess('Account created successfully.')
        setFields(emptyFields)
        return
      }

      const problem = await response.json() as {
        errors?: RegistrationErrors
        detail?: string
        title?: string
      }
      if (problem.errors) {
        setErrors(problem.errors)
      } else {
        setFormError(problem.detail ?? problem.title ?? 'Registration could not be completed.')
      }
    } catch {
      setFormError('Could not connect to the registration service. Please try again.')
    } finally {
      setSubmitting(false)
    }
  }

  return (
    <section aria-labelledby="registration-heading">
      <h2 id="registration-heading">Create a customer account</h2>
      <form aria-label="Create customer account" noValidate onSubmit={submitRegistration}>
        <label>
          Full name
          <input
            autoComplete="name"
            name="name"
            required
            value={fields.name}
            aria-invalid={Boolean(errors.name)}
            aria-describedby={errors.name ? 'name-error' : undefined}
            onChange={(event) => updateField('name', event.target.value)}
          />
        </label>
        {errors.name && <p className="field-error" id="name-error">{errors.name[0]}</p>}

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
            aria-describedby={errors.email ? 'email-error' : undefined}
            onChange={(event) => updateField('email', event.target.value)}
          />
        </label>
        {errors.email && <p className="field-error" id="email-error">{errors.email[0]}</p>}

        <label>
          Phone number
          <input
            autoComplete="tel"
            name="phoneNumber"
            required
            type="tel"
            value={fields.phoneNumber}
            aria-invalid={Boolean(errors.phoneNumber)}
            aria-describedby={errors.phoneNumber ? 'phone-error' : undefined}
            onChange={(event) => updateField('phoneNumber', event.target.value)}
          />
        </label>
        {errors.phoneNumber && <p className="field-error" id="phone-error">{errors.phoneNumber[0]}</p>}

        <label>
          Password
          <input
            autoComplete="new-password"
            maxLength={64}
            minLength={8}
            name="password"
            required
            type="password"
            value={fields.password}
            aria-invalid={Boolean(errors.password)}
            aria-describedby={errors.password ? 'password-error' : undefined}
            onChange={(event) => updateField('password', event.target.value)}
          />
        </label>
        {errors.password && <p className="field-error" id="password-error">{errors.password[0]}</p>}

        {formError && <p className="form-error" role="alert">{formError}</p>}
        {success && <SuccessNotice>{success}</SuccessNotice>}
        <button disabled={submitting} type="submit">
          {submitting ? 'Creating account…' : 'Create account'}
        </button>
      </form>
    </section>
  )
}
