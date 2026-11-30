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
