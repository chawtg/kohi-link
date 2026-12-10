import { useEffect, useState } from 'react'
import StatusBadge from './ui/StatusBadge'
import EmptyState from './ui/EmptyState'
import SkeletonRows from './ui/SkeletonRows'

type CustomerBooking = {
  reference: string
  pickupDate: string
  slot: string
  status: string
  canCancel: boolean
  cancellationUnavailableMessage: string | null
  canReschedule: boolean
  reschedulingUnavailableMessage: string | null
}

type CustomerBookingsProps = {
  apiBaseUrl: string
}

function formatPickupDate(pickupDate: string) {
  return new Intl.DateTimeFormat('en-NZ', {
    dateStyle: 'medium',
    timeZone: 'UTC',
  }).format(new Date(`${pickupDate}T00:00:00Z`))
}

export default function CustomerBookings({ apiBaseUrl }: CustomerBookingsProps) {
  const [bookings, setBookings] = useState<CustomerBooking[]>([])
  const [loading, setLoading] = useState(true)
  const [error, setError] = useState('')
  const [cancellationError, setCancellationError] = useState('')
  const [cancellingReference, setCancellingReference] = useState<string | null>(null)
  const [reschedulingReference, setReschedulingReference] = useState<string | null>(null)
  const [isRescheduling, setIsRescheduling] = useState(false)
  const [rescheduleDate, setRescheduleDate] = useState('')
  const [rescheduleSlot, setRescheduleSlot] = useState('')
  const [reschedulingError, setReschedulingError] = useState('')

  useEffect(() => {
    let active = true
    fetch(`${apiBaseUrl}/api/bookings`, { credentials: 'include' })
      .then(async (response) => {
        if (!response.ok) {
          throw new Error('Could not load your bookings. Please try again.')
        }
        return response.json() as Promise<CustomerBooking[]>
      })
      .then((result) => {
        if (active) {
          setBookings(result)
          setError('')
        }
      })
      .catch(() => {
        if (active) setError('Could not load your bookings. Please try again.')
      })
      .finally(() => {
        if (active) setLoading(false)
      })

    return () => {
      active = false
    }
  }, [apiBaseUrl])

  async function cancelBooking(booking: CustomerBooking) {
    if (!window.confirm(`Cancel pickup ${booking.reference}?`)) return

    setCancellationError('')
    setCancellingReference(booking.reference)
    try {
      const response = await fetch(
        `${apiBaseUrl}/api/bookings/${encodeURIComponent(booking.reference)}/cancel`,
        { method: 'POST', credentials: 'include' },
      )
      if (!response.ok) {
        const problem = await response.json() as { detail?: string }
        throw new Error(problem.detail ?? 'Could not cancel this pickup. Please try again.')
      }

      setBookings((current) => current.map((currentBooking) =>
        currentBooking.reference === booking.reference
          ? {
            ...currentBooking,
            status: 'Cancelled',
            canCancel: false,
            cancellationUnavailableMessage: 'This booking is already cancelled.',
          }
          : currentBooking,
      ))
    } catch (cancelError) {
      setCancellationError(
        cancelError instanceof Error
          ? cancelError.message
          : 'Could not cancel this pickup. Please try again.',
      )
    } finally {
      setCancellingReference(null)
    }
  }

  async function rescheduleBooking(booking: CustomerBooking) {
    setReschedulingError('')
    setReschedulingReference(booking.reference)
    setIsRescheduling(true)
    try {
      const response = await fetch(
        `${apiBaseUrl}/api/bookings/${encodeURIComponent(booking.reference)}/reschedule`,
        {
          method: 'POST',
          credentials: 'include',
          headers: { 'Content-Type': 'application/json' },
          body: JSON.stringify({ pickupDate: rescheduleDate, slot: rescheduleSlot }),
        },
      )
      if (!response.ok) {
        const problem = await response.json() as { detail?: string; title?: string }
        throw new Error(
          problem.detail ?? problem.title ?? 'Could not reschedule this pickup. Please try again.',
        )
      }

      setBookings((current) => current.map((currentBooking) =>
        currentBooking.reference === booking.reference
          ? {
            ...currentBooking,
            pickupDate: rescheduleDate,
            slot: rescheduleSlot,
            status: 'Rescheduled',
            canCancel: true,
            cancellationUnavailableMessage: null,
            canReschedule: false,
            reschedulingUnavailableMessage: 'This booking cannot be rescheduled.',
          }
          : currentBooking,
      ))
      setReschedulingReference(null)
      setRescheduleDate('')
      setRescheduleSlot('')
    } catch (rescheduleError) {
      setReschedulingError(
        rescheduleError instanceof Error
          ? rescheduleError.message
          : 'Could not reschedule this pickup. Please try again.',
      )
    } finally {
      setReschedulingReference(null)
      setIsRescheduling(false)
    }
  }

  return (
    <section aria-label="Bookings">
      {loading && <SkeletonRows label="Loading bookings…" />}
      {error && <p role="alert">{error}</p>}
      {cancellationError && <p role="alert">{cancellationError}</p>}
      {reschedulingError && <p role="alert">{reschedulingError}</p>}
      {!loading && !error && bookings.length === 0 && (
        <EmptyState
          message="No bookings yet."
          nextAction={<a href="/bookings/new">Book a pickup</a>}
        />
      )}
      {!loading && !error && bookings.length > 0 && (
        <div className="data-table-wrap">
          <table
            aria-label="My bookings"
            className="data-table data-table--stacked customer-bookings__table"
          >
            <colgroup>
              <col className="customer-bookings__column--reference" />
              <col className="customer-bookings__column--date" />
              <col className="customer-bookings__column--slot" />
              <col className="customer-bookings__column--status" />
              <col className="customer-bookings__column--actions" />
            </colgroup>
            <thead>
              <tr>
                <th scope="col">Reference</th>
                <th scope="col">Pickup date</th>
                <th scope="col">Time slot</th>
                <th scope="col">Status</th>
                <th scope="col">Actions</th>
              </tr>
            </thead>
            <tbody>
              {bookings.map((booking) => (
                <tr className="data-table__row" key={booking.reference}>
                  <td data-label="Reference">{booking.reference}</td>
                  <td data-label="Pickup date">{formatPickupDate(booking.pickupDate)}</td>
                  <td data-label="Time slot">{booking.slot}</td>
                  <td data-label="Status"><StatusBadge status={booking.status} /></td>
                  <td data-label="Actions">
                    <div className="data-table__actions">
                      {booking.canCancel
                        ? (
                          <button
                            type="button"
                            disabled={cancellingReference === booking.reference}
                            onClick={() => void cancelBooking(booking)}
                          >
                            {cancellingReference === booking.reference ? 'Cancelling…' : 'Cancel'}
                          </button>
                        )
                        : <span>{booking.cancellationUnavailableMessage}</span>}
                      {booking.canReschedule
                        ? (
                          <button
                            type="button"
                            disabled={reschedulingReference === booking.reference}
                            onClick={() => {
                              setReschedulingError('')
                              setRescheduleDate('')
                              setRescheduleSlot('')
                              setReschedulingReference(
                                reschedulingReference === booking.reference ? null : booking.reference,
                              )
                            }}
                          >
                            Reschedule
                          </button>
                        )
                        : <span>{booking.reschedulingUnavailableMessage}</span>}
                    </div>
                    {reschedulingReference === booking.reference && (
                      <div>
                        <label>
                          New pickup date
                          <input
                            type="date"
                            required
                            value={rescheduleDate}
                            onChange={(event) => setRescheduleDate(event.target.value)}
                          />
                        </label>
                        <label>
                          New time slot
                          <select
                            required
                            value={rescheduleSlot}
                            onChange={(event) => setRescheduleSlot(event.target.value)}
                          >
                            <option value="">Choose a time slot</option>
                            <option value="Morning">Morning</option>
                            <option value="Afternoon">Afternoon</option>
                          </select>
                        </label>
                        <button
                          type="button"
                          disabled={!rescheduleDate || !rescheduleSlot || isRescheduling}
                          onClick={() => void rescheduleBooking(booking)}
                        >
                          {isRescheduling ? 'Rescheduling…' : 'Confirm reschedule'}
                        </button>
                        <button
                          type="button"
                          disabled={isRescheduling}
                          onClick={() => setReschedulingReference(null)}
                        >
                          Keep current pickup
                        </button>
                      </div>
                    )}
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}
    </section>
  )
}
