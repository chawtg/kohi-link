import { fireEvent, render, screen } from '@testing-library/react'
import { describe, expect, it, vi } from 'vitest'
import Avatar from './Avatar'
import Button from './Button'
import Card from './Card'
import ConfirmDialog from './ConfirmDialog'
import EmptyState from './EmptyState'
import FormField from './FormField'
import PageHeader from './PageHeader'
import RouteLinePattern from './RouteLinePattern'
import RouteTimeline from './RouteTimeline'
import Skeleton from './Skeleton'
import StatCard from './StatCard'
import StatusStepper from './StatusStepper'
import Toast from './Toast'

describe('shared UI components', () => {
  it('renders Button variants and loading state accessibly', () => {
    const { rerender } = render(<Button>Save</Button>)
    expect(screen.getByRole('button', { name: 'Save' })).toBeEnabled()
    rerender(<Button loading loadingLabel="Saving">Save</Button>)
    expect(screen.getByRole('button', { name: 'Saving' })).toBeDisabled()
  })

  it('renders Card content', () => {
    render(<Card>Card content</Card>)
    expect(screen.getByText('Card content')).toBeInTheDocument()
  })

  it('renders a StatCard icon, number and label', () => {
    render(<StatCard icon={<span>Icon</span>} number={4} label="Attention" />)
    expect(screen.getByText('4')).toBeInTheDocument()
    expect(screen.getByText('Attention')).toBeInTheDocument()
  })

  it('renders PageHeader title, subtitle and action', () => {
    render(<PageHeader title="Today" subtitle="Routes" primaryAction={<button type="button">Add</button>} />)
    expect(screen.getByRole('heading', { name: 'Today' })).toBeInTheDocument()
    expect(screen.getByText('Routes')).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Add' })).toBeInTheDocument()
  })

  it('renders Avatar initials', () => {
    render(<Avatar name="Aroha Smith" />)
    expect(screen.getByRole('img', { name: 'Aroha Smith' })).toHaveTextContent('AS')
  })

  it('renders EmptyState message and next action', () => {
    render(<EmptyState message="Nothing here" nextAction={<button type="button">Add</button>} />)
    expect(screen.getByText('Nothing here')).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Add' })).toBeInTheDocument()
  })

  it('renders an aria-hidden RouteLinePattern', () => {
    const { container } = render(<RouteLinePattern />)
    expect(container.querySelector('svg')).toHaveAttribute('aria-hidden', 'true')
  })

  it('renders RouteTimeline with an accessible list label', () => {
    render(<RouteTimeline items={[{ id: '1', label: 'Stop one', active: true }]} />)
    expect(screen.getByRole('list', { name: 'Route stops' })).toBeInTheDocument()
  })

  it('renders StatusStepper with the current step', () => {
    render(<StatusStepper currentStatus="Assigned" />)
    expect(screen.getByRole('list', { name: 'Pickup status' })).toBeInTheDocument()
  })

  it('links FormField helper and error text to the field', () => {
    render(
      <FormField id="address" label="Address" helper="Include the suburb" error="Address required">
        <input id="address" />
      </FormField>,
    )
    const input = screen.getByRole('textbox', { name: 'Address' })
    expect(input).toHaveAttribute('aria-describedby', 'address-helper address-error')
    expect(input).toHaveAttribute('aria-invalid', 'true')
  })

  it('opens ConfirmDialog and confirms the action', () => {
    const onConfirm = vi.fn()
    render(
      <ConfirmDialog
        open
        onOpenChange={() => undefined}
        title="Cancel booking?"
        description="This cannot be undone."
        confirmLabel="Cancel booking"
        destructive
        onConfirm={onConfirm}
      />,
    )
    expect(screen.getByRole('dialog', { name: 'Cancel booking?' })).toBeInTheDocument()
    fireEvent.click(screen.getByRole('button', { name: 'Cancel booking' }))
    expect(onConfirm).toHaveBeenCalledOnce()
  })

  it('renders Toast with a status role', () => {
    render(<Toast message="Saved" tone="success" />)
    expect(screen.getByRole('status')).toHaveTextContent('Saved')
  })

  it('renders an accessible Skeleton', () => {
    render(<Skeleton label="Loading routes" />)
    expect(screen.getByRole('status', { name: 'Loading routes' })).toBeInTheDocument()
  })
})
