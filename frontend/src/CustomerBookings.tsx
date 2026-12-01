import { useEffect, useState } from 'react'

type CustomerBooking = {
  reference: string
  pickupDate: string
  slot: string
  status: string
  canCancel: boolean
  cancellationUnavailableMessage: string | null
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
  const [refreshVersion, setRefreshVersion] = useState(0)
  const [cancellationError, setCancellationError] = useState('')
  const [cancellingReference, setCancellingReference] = useState<string | null>(null)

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
  }, [apiBaseUrl, refreshVersion])

  function refreshBookings() {
    setLoading(true)
    setRefreshVersion((current) => current + 1)
  }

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

  return (
    <section aria-labelledby="my-bookings-heading">
      <h2 id="my-bookings-heading">My bookings</h2>
      <button type="button" disabled={loading} onClick={refreshBookings}>Refresh</button>
      {loading && <p role="status">Loading bookings…</p>}
      {error && <p role="alert">{error}</p>}
      {cancellationError && <p role="alert">{cancellationError}</p>}
      {!loading && !error && bookings.length === 0 && (
        <p>
          No bookings yet. <a href="#book-a-pickup">Book a pickup</a>
        </p>
      )}
      {!loading && !error && bookings.length > 0 && (
        <table aria-label="My bookings">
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
              <tr key={booking.reference}>
                <td>{booking.reference}</td>
                <td>{formatPickupDate(booking.pickupDate)}</td>
                <td>{booking.slot}</td>
                <td>{booking.status}</td>
                <td>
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
                    : booking.cancellationUnavailableMessage}
                </td>
              </tr>
            ))}
          </tbody>
        </table>
      )}
    </section>
  )
}
