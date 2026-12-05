import { ArrowDown, ArrowUp, ArrowUpDown, X } from 'lucide-react'
import { useEffect, useMemo, useRef, useState, type FormEvent } from 'react'
import Button from './ui/Button'
import Card from './ui/Card'
import EmptyState from './ui/EmptyState'
import RouteTimeline from './ui/RouteTimeline'
import SkeletonRows from './ui/SkeletonRows'
import StatusBadge from './ui/StatusBadge'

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

type SortKey = 'reference' | 'suburb' | 'pickupDate' | 'status'
type SortDirection = 'ascending' | 'descending'
type Sort = { key: SortKey; direction: SortDirection } | null

const sortableColumns: Array<{ key: SortKey; label: string }> = [
  { key: 'reference', label: 'Reference' },
  { key: 'suburb', label: 'Area' },
  { key: 'pickupDate', label: 'Pickup date' },
]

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

function readFiltersFromUrl(): Filters {
  const search = new URLSearchParams(window.location.search)
  return {
    status: search.get('status') ?? '',
    pickupDate: search.get('pickupDate') ?? '',
    area: search.get('area') ?? '',
  }
}

function updateRequestUrl(values: Record<string, string | null>) {
  const url = new URL(window.location.href)
  for (const [key, value] of Object.entries(values)) {
    if (value) url.searchParams.set(key, value)
    else url.searchParams.delete(key)
  }
  window.history.pushState(null, '', `${url.pathname}${url.search}${url.hash}`)
}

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

function displayShortDate(date: string): string {
  const [year, month, day] = date.split('-').map(Number)
  return new Intl.DateTimeFormat('en-NZ', {
    day: 'numeric',
    month: 'short',
    year: 'numeric',
  }).format(new Date(year, month - 1, day))
}

function compareBookings(a: BookingListItem, b: BookingListItem, key: SortKey): number {
  if (key === 'status') return statuses.indexOf(a.status) - statuses.indexOf(b.status)
  return a[key].localeCompare(b[key])
}

// Client-side navigation without a router prop: App listens for popstate.
function goToPath(path: string) {
  window.history.pushState(null, '', path)
  window.dispatchEvent(new PopStateEvent('popstate'))
}

function displayDateTime(dateTime: string): string {
  return new Intl.DateTimeFormat('en-NZ', {
    dateStyle: 'medium',
    timeStyle: 'short',
    timeZone: 'Pacific/Auckland',
  }).format(new Date(dateTime))
}

export default function CoordinatorBookings({ apiBaseUrl }: CoordinatorBookingsProps) {
  const [draftFilters, setDraftFilters] = useState(readFiltersFromUrl)
  const [filters, setFilters] = useState(readFiltersFromUrl)
  const [bookings, setBookings] = useState<BookingListItem[]>([])
  const [selectedBookingId, setSelectedBookingId] = useState(
    () => new URLSearchParams(window.location.search).get('bookingId'),
  )
  const [details, setDetails] = useState<BookingDetails | null>(null)
  const [statusHistory, setStatusHistory] = useState<BookingStatusHistoryEntry[] | null>(null)
  const [statusHistoryOpen, setStatusHistoryOpen] = useState(
    () => new URLSearchParams(window.location.search).get('history') === '1',
  )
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
  const [sort, setSort] = useState<Sort>(null)
  const panelHeadingRef = useRef<HTMLHeadingElement>(null)
  const detailsId = details?.id

  const sortedBookings = useMemo(() => {
    if (!sort) return bookings
    const direction = sort.direction === 'ascending' ? 1 : -1
    return [...bookings].sort((a, b) => direction * compareBookings(a, b, sort.key))
  }, [bookings, sort])

  useEffect(() => {
    if (detailsId) panelHeadingRef.current?.focus()
  }, [detailsId])

  useEffect(() => {
    function syncViewWithUrl() {
      setFilters(readFiltersFromUrl())
      setDraftFilters(readFiltersFromUrl())
      const search = new URLSearchParams(window.location.search)
      setSelectedBookingId(search.get('bookingId'))
      setStatusHistoryOpen(search.get('history') === '1')
    }

    window.addEventListener('popstate', syncViewWithUrl)
    return () => window.removeEventListener('popstate', syncViewWithUrl)
  }, [])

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
    updateRequestUrl({
      status: draftFilters.status,
      pickupDate: draftFilters.pickupDate,
      area: draftFilters.area.trim(),
    })
    setLoading(true)
    setLoadError('')
    setAcceptanceError('')
    setMessage('')
    setFilters({ ...draftFilters })
  }

  function clearFilters() {
    updateRequestUrl({ status: null, pickupDate: null, area: null })
    setLoading(true)
    setLoadError('')
    setAcceptanceError('')
    setDraftFilters(emptyFilters)
    setFilters(emptyFilters)
    setMessage('')
  }

  function openBooking(bookingId: string) {
    updateRequestUrl({ bookingId, history: null })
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
    updateRequestUrl({ bookingId: null, history: null })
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
      updateRequestUrl({ history: null })
      setStatusHistoryOpen(false)
      return
    }

    updateRequestUrl({ history: '1' })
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

  function toggleSort(key: SortKey) {
    setSort((current) => {
      if (current?.key !== key) return { key, direction: 'ascending' }
      return current.direction === 'ascending' ? { key, direction: 'descending' } : null
    })
  }

  function sortState(key: SortKey): SortDirection | 'none' {
    return sort?.key === key ? sort.direction : 'none'
  }

  function sortIcon(key: SortKey) {
    const state = sortState(key)
    if (state === 'ascending') return <ArrowUp aria-hidden="true" size={16} />
    if (state === 'descending') return <ArrowDown aria-hidden="true" size={16} />
    return <ArrowUpDown aria-hidden="true" size={16} />
  }

  const hasActiveFilters = Object.values(filters).some((value) => value.trim() !== '')

  function acceptButton(bookingId: string) {
    return (
      <Button
        disabled={acceptingId === bookingId}
        type="button"
        onClick={() => void acceptBooking(bookingId)}
      >
        {acceptingId === bookingId ? 'Accepting…' : 'Accept pickup'}
      </Button>
    )
  }

  return (
    <section aria-labelledby="pickup-requests-heading" className="requests">
      <h2 id="pickup-requests-heading">Incoming pickup requests</h2>

      <form aria-label="Filter pickup requests" className="requests__filters" onSubmit={applyFilters}>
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

        <div className="requests__filter-actions">
          <Button type="submit">Apply filters</Button>
          <Button
            disabled={!hasActiveFilters && !Object.values(draftFilters).some((value) => value.trim())}
            type="button"
            variant="secondary"
            onClick={clearFilters}
          >
            Clear filters
          </Button>
        </div>
      </form>

      {message && <p className="form-success" role="status">{message}</p>}
      {acceptanceError && <p className="form-error" role="alert">{acceptanceError}</p>}
      {loading && <SkeletonRows label="Loading pickup requests…" rows={5} />}
      {loadError && <p className="form-error" role="alert">{loadError}</p>}

      {!loading && !loadError && (
        <div className={selectedBookingId ? 'requests__layout requests__layout--panel' : 'requests__layout'}>
          <div className="requests__list">
            {bookings.length === 0
              ? <EmptyState message="No pickups found" />
              : (
                <div className="data-table-wrap">
                  <table aria-label="Pickup requests" className="data-table data-table--stacked">
                    <thead>
                      <tr>
                        {sortableColumns.slice(0, 3).map((column) => (
                          <th aria-sort={sortState(column.key)} key={column.key} scope="col">
                            <button
                              className="data-table__sort"
                              type="button"
                              onClick={() => toggleSort(column.key)}
                            >
                              {column.label}
                              {sortIcon(column.key)}
                            </button>
                          </th>
                        ))}
                        <th scope="col">Time slot</th>
                        <th aria-sort={sortState('status')} scope="col">
                          <button
                            className="data-table__sort"
                            type="button"
                            onClick={() => toggleSort('status')}
                          >
                            Pickup status
                            {sortIcon('status')}
                          </button>
                        </th>
                        <th scope="col">Actions</th>
                      </tr>
                    </thead>
                    <tbody>
                      {sortedBookings.map((booking) => (
                        <tr
                          className={booking.id === selectedBookingId
                            ? 'data-table__row data-table__row--selected'
                            : 'data-table__row'}
                          key={booking.id}
                        >
                          <td data-label="Reference"><strong>{booking.reference}</strong></td>
                          <td data-label="Area">{booking.suburb}</td>
                          <td data-label="Pickup date">{displayShortDate(booking.pickupDate)}</td>
                          <td data-label="Time slot">{booking.slot}</td>
                          <td data-label="Status">
                            <StatusBadge status={booking.status} />
                            {booking.failureReason && (
                              <p className="data-table__note">Failure reason: {booking.failureReason}</p>
                            )}
                          </td>
                          <td data-label="Actions">
                            <div className="data-table__actions">
                              <Button
                                type="button"
                                variant="secondary"
                                onClick={() => openBooking(booking.id)}
                              >
                                View details
                              </Button>
                              {['Requested', 'Rescheduled'].includes(booking.status)
                                && acceptButton(booking.id)}
                            </div>
                          </td>
                        </tr>
                      ))}
                    </tbody>
                  </table>
                </div>
              )}
          </div>

          {selectedBookingId && (
            <aside aria-labelledby="pickup-details-heading" className="requests__panel">
              <Card className="requests__panel-card">
                <header className="requests__panel-header">
                  <h3 id="pickup-details-heading" ref={panelHeadingRef} tabIndex={-1}>
                    Pickup details{details && ` — ${details.reference}`}
                  </h3>
                  <Button
                    iconOnlyLabel="Close details"
                    type="button"
                    variant="ghost"
                    onClick={closeBooking}
                  >
                    <X aria-hidden="true" size={20} />
                  </Button>
                </header>
                {detailsLoading && <p>Loading pickup details…</p>}
                {detailsError && <p className="form-error" role="alert">{detailsError}</p>}
                {details && (
                  <div className="requests__panel-body">
                    <dl className="detail-list">
                      <dt>Status</dt>
                      <dd><StatusBadge status={details.status} /></dd>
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
                    <ul aria-label="Pickup items" className="requests__items">
                      {details.items.map((item, index) => (
                        <li key={`${details.id}-${index}`}>
                          {item.sizePreset} — {item.weightKg} kg
                        </li>
                      ))}
                    </ul>

                    <div className="requests__panel-actions">
                      {['Requested', 'Rescheduled'].includes(details.status)
                        && acceptButton(details.id)}
                      {details.status === 'Scheduled' && (
                        <a
                          className="requests__assign-link"
                          href={`/coordinator/routes?date=${details.pickupDate}&tab=changes`}
                          onClick={(event) => {
                            event.preventDefault()
                            goToPath(`/coordinator/routes?date=${details.pickupDate}&tab=changes`)
                          }}
                        >
                          Assign to a route
                        </a>
                      )}
                      <Button
                        aria-controls={`status-history-${details.id}`}
                        aria-expanded={statusHistoryOpen}
                        type="button"
                        variant="secondary"
                        onClick={toggleStatusHistory}
                      >
                        {statusHistoryOpen ? 'Hide status history' : 'View status history'}
                      </Button>
                    </div>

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
                          <RouteTimeline
                            label="Status history"
                            items={statusHistory.map((entry, index) => ({
                              id: entry.id,
                              complete: true,
                              active: index === statusHistory.length - 1,
                              label: (
                                <div className="requests__history-entry">
                                  <strong>
                                    <StatusBadge status={entry.fromStatus} />
                                    {' → '}
                                    <StatusBadge status={entry.toStatus} />
                                  </strong>
                                  <p>
                                    {entry.changedBy} ·{' '}
                                    <time dateTime={entry.changedAt}>
                                      {displayDateTime(entry.changedAt)}
                                    </time>
                                  </p>
                                  {entry.note && <p>{entry.note}</p>}
                                </div>
                              ),
                            }))}
                          />
                        )}
                      </section>
                    )}
                  </div>
                )}
              </Card>
            </aside>
          )}
        </div>
      )}
    </section>
  )
}
