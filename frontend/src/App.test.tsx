import { render, screen } from '@testing-library/react'
import { describe, expect, it } from 'vitest'
import App from './App'

describe('App', () => {
  it('shows the product name', () => {
    render(<App />)
    expect(screen.getByRole('heading', { name: 'KohiLink' })).toBeInTheDocument()
  })

  it('lists the three role areas', () => {
    render(<App />)
    expect(screen.getByText('Customer')).toBeInTheDocument()
    expect(screen.getByText('Coordinator')).toBeInTheDocument()
    expect(screen.getByText('Driver')).toBeInTheDocument()
  })
})
