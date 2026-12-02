import { useEffect, useState, type FormEvent } from 'react'

type BookingListItem = {
  id: string
  reference: string
  suburb: string
  pickupDate: string
  slot: string
  status: string
  failureReason: string | null
}

type BookingDetails = BookingListItem & {
  address: string
  accessNotes: string | null
  contactNumber: string
  failureNote: string | null
  items: Array<{
    sizePreset: string
    weightKg: number
  }>
}

type BookingStatusHistoryEntry = {
  id: string
  fromStatus: string
  toStatus: string
  changedBy: string
  changedAt: string
  note: string | null
}

type Filters = {
  status: string
  pickupDate: string
  area: string
}

type CoordinatorBookingsProps = {
  apiBaseUrl: string
}

const emptyFilters: Filters = { status: '', pickupDate: '', area: '' }
const statuses = [
  'Requested',
  'Rescheduled',
  'Scheduled',
  'Assigned',
  'En route',
  'Collected',
  'Failed',
  'Cancelled',
]

async function readProblem(response: Response, fallback: string): Promise<string> {
  try {
    const problem = await response.json() as { detail?: string; title?: string }
    return problem.detail ?? problem.title ?? fallback
  } catch {
    return fallback
  }
}

function displayDate(date: string): string {
  const [year, month, day] = date.split('-').map(Number)
  return new Intl.DateTimeFormat('en-NZ', {
    day: 'numeric',
    month: 'long',
    year: 'numeric',
  }).format(new Date(year, month - 1, day))
}

function displayDateTime(dateTime: string): string {
  return new Intl.DateTimeFormat('en-NZ', {
    dateStyle: 'medium',
    timeStyle: 'short',
    timeZone: 'Pacific/Auckland',
  }).format(new Date(dateTime))
}

export default function CoordinatorBookings({ apiBaseUrl }: CoordinatorBookingsProps) {
  const [draftFilters, setDraftFilters] = useState<Filters>(emptyFilters)
  const [filters, setFilters] = useState<Filters>(emptyFilters)
  const [bookings, setBookings] = useState<BookingListItem[]>([])
  const [selectedBookingId, setSelectedBookingId] = useState<string | null>(null)
  const [details, setDetails] = useState<BookingDetails | null>(null)
  const [statusHistory, setStatusHistory] = useState<BookingStatusHistoryEntry[] | null>(null)
  const [statusHistoryOpen, setStatusHistoryOpen] = useState(false)
  const [loading, setLoading] = useState(true)
  const [detailsLoading, setDetailsLoading] = useState(false)
  const [statusHistoryLoading, setStatusHistoryLoading] = useState(false)
  const [loadError, setLoadError] = useState('')
  const [detailsError, setDetailsError] = useState('')
  const [statusHistoryError, setStatusHistoryError] = useState('')
  const [acceptanceError, setAcceptanceError] = useState('')
  const [message, setMessage] = useState('')
  const [acceptingId, setAcceptingId] = useState<string | null>(null)
  const [refreshVersion, setRefreshVersion] = useState(0)

  useEffect(() => {
    let active = true
    const query = new URLSearchParams()
    if (filters.status) query.set('status', filters.status)
    if (filters.pickupDate) query.set('pickupDate', filters.pickupDate)
    if (filters.area.trim()) query.set('area', filters.area.trim())
    const suffix = query.size > 0 ? `?${query.toString()}` : ''

    fetch(`${apiBaseUrl}/api/coordinator/bookings${suffix}`, { credentials: 'include' })
      .then(async (response) => {
        if (!response.ok) {
          throw new Error(await readProblem(response, 'Could not load pickup requests.'))
        }
        return await response.json() as BookingListItem[]
      })
      .then((result) => {
        if (active) setBookings(result)
      })
      .catch((error: unknown) => {
        if (active) {
          setLoadError(error instanceof Error
            ? error.message
            : 'Could not load pickup requests. Please try again.')
        }
      })
      .finally(() => {
        if (active) setLoading(false)
      })

    return () => {
      active = false
    }
  }, [apiBaseUrl, filters, refreshVersion])

  useEffect(() => {
    if (!selectedBookingId) {
      return
    }

    let active = true
    fetch(`${apiBaseUrl}/api/coordinator/bookings/${selectedBookingId}`, {
      credentials: 'include',
    })
      .then(async (response) => {
        if (!response.ok) {
          throw new Error(await readProblem(response, 'Could not load pickup details.'))
        }
        return await response.json() as BookingDetails
      })
      .then((booking) => {
        if (active) setDetails(booking)
      })
      .catch((error: unknown) => {
        if (active) {
          setDetailsError(error instanceof Error
            ? error.message
            : 'Could not load pickup details. Please try again.')
        }
      })
      .finally(() => {
        if (active) setDetailsLoading(false)
      })

    return () => {
      active = false
    }
  }, [apiBaseUrl, selectedBookingId])

  useEffect(() => {
    if (!selectedBookingId || !statusHistoryOpen) {
      return
    }

    let active = true
    fetch(`${apiBaseUrl}/api/coordinator/bookings/${selectedBookingId}/history`, {
      credentials: 'include',
    })
      .then(async (response) => {
        if (!response.ok) {
          throw new Error(await readProblem(response, 'Could not load pickup status history.'))
        }
        return await response.json() as BookingStatusHistoryEntry[]
      })
      .then((history) => {
        if (active) setStatusHistory(history)
      })
      .catch((error: unknown) => {
        if (active) {
          setStatusHistoryError(error instanceof Error
            ? error.message
            : 'Could not load pickup status history. Please try again.')
        }
      })
      .finally(() => {
        if (active) setStatusHistoryLoading(false)
      })

    return () => {
      active = false
    }
  }, [apiBaseUrl, selectedBookingId, statusHistoryOpen])

  function updateDraftFilter(field: keyof Filters, value: string) {
    setDraftFilters((current) => ({ ...current, [field]: value }))
  }

  function applyFilters(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    setLoading(true)
    setLoadError('')
    setAcceptanceError('')
    setMessage('')
    setFilters({ ...draftFilters })
  }

  function clearFilters() {
    setLoading(true)
    setLoadError('')
    setAcceptanceError('')
    setDraftFilters(emptyFilters)
    setFilters(emptyFilters)
    setMessage('')
  }

  function openBooking(bookingId: string) {
    setDetails(null)
    setDetailsLoading(true)
    setDetailsError('')
    setStatusHistory(null)
    setStatusHistoryOpen(false)
    setStatusHistoryLoading(false)
    setStatusHistoryError('')
    setSelectedBookingId(bookingId)
  }

  function closeBooking() {
    setDetails(null)
    setDetailsLoading(false)
    setDetailsError('')
    setStatusHistory(null)
    setStatusHistoryOpen(false)
    setStatusHistoryLoading(false)
    setStatusHistoryError('')
    setSelectedBookingId(null)
  }

  function toggleStatusHistory() {
    if (statusHistoryOpen) {
      setStatusHistoryOpen(false)
      return
    }

    setStatusHistory(null)
    setStatusHistoryLoading(true)
    setStatusHistoryError('')
    setStatusHistoryOpen(true)
  }

  async function acceptBooking(bookingId: string) {
    setAcceptingId(bookingId)
    setAcceptanceError('')
    setMessage('')
    try {
      const response = await fetch(
        `${apiBaseUrl}/api/coordinator/bookings/${bookingId}/accept`,
        { method: 'POST', credentials: 'include' },
      )
      if (!response.ok) {
        throw new Error(await readProblem(response, 'Could not accept this pickup.'))
      }

      if (details?.id === bookingId) {
        setDetails({ ...details, status: 'Scheduled' })
      }
      setMessage('Pickup accepted and scheduled.')
      setLoading(true)
      setLoadError('')
      setRefreshVersion((version) => version + 1)
    } catch (error) {
      setAcceptanceError(error instanceof Error
        ? error.message
        : 'Could not accept this pickup. Please try again.')
    } finally {
      setAcceptingId(null)
    }
  }

  const hasActiveFilters = Object.values(filters).some((value) => value.trim() !== '')

  return (
    <section aria-labelledby="pickup-requests-heading">
      <h2 id="pickup-requests-heading">Incoming pickup requests</h2>

      <form aria-label="Filter pickup requests" onSubmit={applyFilters}>
        <label>
          Status
          <select
            name="status"
            value={draftFilters.status}
            onChange={(event) => updateDraftFilter('status', event.target.value)}
          >
            <option value="">All statuses</option>
            {statuses.map((status) => <option key={status} value={status}>{status}</option>)}
          </select>
        </label>

        <label>
          Pickup date
          <input
            name="pickupDate"
            type="date"
            value={draftFilters.pickupDate}
            onChange={(event) => updateDraftFilter('pickupDate', event.target.value)}
          />
        </label>

        <label>
          Area (suburb)
          <input
            autoComplete="address-level2"
            name="area"
            value={draftFilters.area}
            onChange={(event) => updateDraftFilter('area', event.target.value)}
          />
        </label>

        <button type="submit">Apply filters</button>
        <button
          disabled={!hasActiveFilters && !Object.values(draftFilters).some((value) => value.trim())}
          type="button"
          onClick={clearFilters}
        >
          Clear filters
        </button>
      </form>

      {message && <p className="form-success" role="status">{message}</p>}
      {acceptanceError && <p className="form-error" role="alert">{acceptanceError}</p>}
      {loading && <p>Loading pickup requests…</p>}
      {loadError && <p className="form-error" role="alert">{loadError}</p>}

      {!loading && !loadError && selectedBookingId && (
        <section aria-labelledby="pickup-details-heading">
          <button type="button" onClick={closeBooking}>
            Back to pickup requests
          </button>
          {detailsLoading && <p>Loading pickup details…</p>}
          {detailsError && <p className="form-error" role="alert">{detailsError}</p>}
          {details && (
            <div>
              <h3 id="pickup-details-heading">Pickup details — {details.reference}</h3>
              <dl>
                <dt>Address</dt>
                <dd>{details.address}</dd>
                <dt>Suburb</dt>
                <dd>{details.suburb}</dd>
                <dt>Access notes</dt>
                <dd>{details.accessNotes || 'None provided'}</dd>
                <dt>Pickup date</dt>
                <dd>{displayDate(details.pickupDate)}</dd>
                <dt>Time slot</dt>
                <dd>{details.slot}</dd>
                <dt>Contact number</dt>
                <dd>{details.contactNumber}</dd>
                {details.failureReason && (
                  <>
                    <dt>Failure reason</dt>
                    <dd>{details.failureReason}</dd>
                    {details.failureNote && (
                      <>
                        <dt>Failure note</dt>
                        <dd>{details.failureNote}</dd>
                      </>
                    )}
                  </>
                )}
              </dl>
              <h4>Items</h4>
              <ul aria-label="Pickup items">
                {details.items.map((item, index) => (
                  <li key={`${details.id}-${index}`}>
                    {item.sizePreset} — {item.weightKg} kg
                  </li>
                ))}
              </ul>
              <button
                type="button"
                aria-expanded={statusHistoryOpen}
                aria-controls={`status-history-${details.id}`}
                onClick={toggleStatusHistory}
              >
                {statusHistoryOpen ? 'Hide status history' : 'View status history'}
              </button>
              {statusHistoryOpen && (
                <section id={`status-history-${details.id}`} aria-labelledby="status-history-heading">
                  <h4 id="status-history-heading">Status history</h4>
                  {statusHistoryLoading && <p>Loading status history…</p>}
                  {statusHistoryError && (
                    <p className="form-error" role="alert">{statusHistoryError}</p>
                  )}
                  {!statusHistoryLoading && !statusHistoryError && statusHistory?.length === 0 && (
                    <p>No status changes recorded.</p>
                  )}
                  {!statusHistoryLoading && !statusHistoryError && statusHistory && statusHistory.length > 0 && (
                    <ol aria-label="Status history">
                      {statusHistory.map((entry) => (
                        <li key={entry.id}>
                          <p><strong>{entry.fromStatus} → {entry.toStatus}</strong></p>
                          <p>
                            {entry.changedBy} ·{' '}
                            <time dateTime={entry.changedAt}>
                              {displayDateTime(entry.changedAt)}
                            </time>
                          </p>
                          {entry.note && <p>{entry.note}</p>}
                        </li>
                      ))}
                    </ol>
                  )}
                </section>
              )}
              {['Requested', 'Rescheduled'].includes(details.status) && (
                <button
                  disabled={acceptingId === details.id}
                  type="button"
                  onClick={() => void acceptBooking(details.id)}
                >
                  {acceptingId === details.id ? 'Accepting…' : 'Accept pickup'}
                </button>
              )}
            </div>
          )}
        </section>
      )}

      {!loading && !loadError && !selectedBookingId && (
        bookings.length === 0
          ? <p>No pickups found</p>
          : (
            <ul aria-label="Pickup requests">
              {bookings.map((booking) => (
                <li key={booking.id}>
                  <article>
                    <h3>{booking.reference}</h3>
                    <p>{booking.suburb} — {displayDate(booking.pickupDate)}</p>
                    <p>{booking.slot} · {booking.status}</p>
                    {booking.failureReason && (
                      <p>Failure reason: {booking.failureReason}</p>
                    )}
                    <button
                      type="button"
                      onClick={() => openBooking(booking.id)}
                    >
                      View details
                    </button>
                    {['Requested', 'Rescheduled'].includes(booking.status) && (
                      <button
                        disabled={acceptingId === booking.id}
                        type="button"
                        onClick={() => void acceptBooking(booking.id)}
                      >
                        {acceptingId === booking.id ? 'Accepting…' : 'Accept pickup'}
                      </button>
                    )}
                  </article>
                </li>
              ))}
            </ul>
          )
      )}
    </section>
  )
}
