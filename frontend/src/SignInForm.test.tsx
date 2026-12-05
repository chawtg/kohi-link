import { fireEvent, render, screen, waitFor } from '@testing-library/react'
import { afterEach, describe, expect, it, vi } from 'vitest'
import SignInForm from './SignInForm'

describe('SignInForm', () => {
  afterEach(() => {
    vi.restoreAllMocks()
  })

  it('shows the generic wrong-password message', async () => {
    vi.stubGlobal('fetch', vi.fn().mockResolvedValue({
      ok: false,
      json: async () => ({ detail: 'Email or password is incorrect' }),
    }))
    render(<SignInForm apiBaseUrl="" onSignedIn={vi.fn()} />)

    fireEvent.change(screen.getByRole('textbox', { name: 'Email' }), {
      target: { value: 'anna@example.com' },
    })
    fireEvent.change(screen.getByLabelText('Password'), {
      target: { value: 'wrong-password' },
    })
    fireEvent.click(screen.getByRole('button', { name: 'Sign in' }))

    await waitFor(() =>
      expect(screen.getByRole('alert')).toHaveTextContent('Email or password is incorrect'))
  })

  it('reports the role after successful sign-in', async () => {
    const onSignedIn = vi.fn()
    vi.stubGlobal('fetch', vi.fn().mockResolvedValue({
      ok: true,
      json: async () => ({ role: 'Customer' }),
    }))
    render(<SignInForm apiBaseUrl="" onSignedIn={onSignedIn} />)

    fireEvent.change(screen.getByRole('textbox', { name: 'Email' }), {
      target: { value: 'anna@example.com' },
    })
    fireEvent.change(screen.getByLabelText('Password'), {
      target: { value: 'password8' },
    })
    fireEvent.click(screen.getByRole('button', { name: 'Sign in' }))

    await waitFor(() =>
      expect(onSignedIn).toHaveBeenCalledWith('Customer', false, 'anna@example.com'))
  })
})

describe('SignInForm presentation', () => {
  afterEach(() => {
    vi.restoreAllMocks()
  })

  it('toggles password visibility without changing the field name or value', () => {
    render(<SignInForm apiBaseUrl="" onSignedIn={vi.fn()} />)
    const password = screen.getByLabelText('Password')
    fireEvent.change(password, { target: { value: 'secret-pass' } })
    const toggle = screen.getByRole('button', { name: 'Show password' })

    expect(password).toHaveAttribute('type', 'password')
    expect(toggle).toHaveAttribute('aria-pressed', 'false')
    fireEvent.click(toggle)
    expect(password).toHaveAttribute('type', 'text')
    expect(password).toHaveValue('secret-pass')
    expect(password).toHaveAttribute('name', 'password')
    expect(toggle).toHaveAttribute('aria-pressed', 'true')
  })

  it('keeps autocomplete hints and shows a busy submit button while signing in', async () => {
    vi.stubGlobal('fetch', vi.fn(() => new Promise(() => {})))
    render(<SignInForm apiBaseUrl="" onSignedIn={vi.fn()} />)

    expect(screen.getByRole('textbox', { name: 'Email' })).toHaveAttribute('autocomplete', 'email')
    expect(screen.getByLabelText('Password')).toHaveAttribute('autocomplete', 'current-password')
    fireEvent.submit(screen.getByRole('form', { name: 'Sign in' }))

    const submit = await screen.findByRole('button', { name: 'Signing in…' })
    expect(submit).toBeDisabled()
    expect(submit).toHaveAttribute('aria-busy', 'true')
  })

  it('shows the lock-out message from the service in an alert', async () => {
    vi.stubGlobal('fetch', vi.fn().mockResolvedValue({
      ok: false,
      json: async () => ({ detail: 'Account locked. Try again later.' }),
    }))
    render(<SignInForm apiBaseUrl="" onSignedIn={vi.fn()} />)
    fireEvent.submit(screen.getByRole('form', { name: 'Sign in' }))

    expect(await screen.findByRole('alert')).toHaveTextContent('Account locked. Try again later.')
  })
})
