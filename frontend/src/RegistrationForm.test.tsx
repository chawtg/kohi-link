import { fireEvent, render, screen } from '@testing-library/react'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import RegistrationForm from './RegistrationForm'

beforeEach(() => {
  vi.stubGlobal('fetch', vi.fn())
})

afterEach(() => {
  vi.unstubAllGlobals()
})

describe('RegistrationForm', () => {
  it('highlights an invalid email and explains the problem', () => {
    render(<RegistrationForm />)

    fireEvent.change(screen.getByLabelText('Email'), { target: { value: 'anna.example.com' } })
    fireEvent.submit(screen.getByRole('form', { name: 'Create customer account' }))

    expect(screen.getByLabelText('Email')).toHaveAttribute('aria-invalid', 'true')
    expect(screen.getByText('Enter a valid email address.')).toBeInTheDocument()
    expect(fetch).not.toHaveBeenCalled()
  })

  it('posts valid account details and confirms registration', async () => {
    vi.mocked(fetch).mockResolvedValue(new Response(null, { status: 201 }))
    render(<RegistrationForm />)

    fireEvent.change(screen.getByLabelText('Full name'), { target: { value: 'Anna Example' } })
    fireEvent.change(screen.getByLabelText('Email'), { target: { value: 'anna@example.com' } })
    fireEvent.change(screen.getByLabelText('Phone number'), { target: { value: '+64210000000' } })
    fireEvent.change(screen.getByLabelText('Password'), { target: { value: 'password8' } })
    fireEvent.submit(screen.getByRole('form', { name: 'Create customer account' }))

    expect(await screen.findByText('Account created successfully.')).toBeInTheDocument()
    expect(fetch).toHaveBeenCalledWith('/api/auth/register', expect.objectContaining({ method: 'POST' }))
  })

  it('highlights an email already in use', async () => {
    vi.mocked(fetch).mockResolvedValue(new Response(JSON.stringify({
      errors: { email: ['Email already in use.'] },
    }), {
      status: 409,
      headers: { 'Content-Type': 'application/problem+json' },
    }))
    render(<RegistrationForm />)

    fireEvent.change(screen.getByLabelText('Email'), { target: { value: 'anna@example.com' } })
    fireEvent.change(screen.getByLabelText('Password'), { target: { value: 'password8' } })
    fireEvent.submit(screen.getByRole('form', { name: 'Create customer account' }))

    expect(await screen.findByText('Email already in use.')).toBeInTheDocument()
    expect(screen.getByLabelText('Email')).toHaveAttribute('aria-invalid', 'true')
  })
})
