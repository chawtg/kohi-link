import * as Dialog from '@radix-ui/react-dialog'
import { Camera, Clock3, MapPin, Navigation, Package } from 'lucide-react'
import { useEffect, useState } from 'react'
import { getAucklandDate } from './aucklandDate'
import RouteAttribution from './ui/RouteAttribution'
import RouteTimeline from './ui/RouteTimeline'
import StatusBadge from './ui/StatusBadge'
import Card from './ui/Card'

type DriverRouteProps = {
  apiBaseUrl: string
  stopId?: string
}

type Route = {
  driverName: string
  pickupDate: string
  vehicleRegistration: string
  stops: Array<{
    bookingId: string
    reference: string
    address: string
    accessNotes: string | null
    suburb: string
    slot: string
    status: string
    arrivedAt: string | null
    failureReason: string | null
    failureNote: string | null
    latitude?: number | null
    longitude?: number | null
    items: Array<{ sizePreset: string; weightKg: number }>
  }>
}

type RouteStop = Route['stops'][number]
type DriverStopAction = 'start' | 'arrive' | 'collect'
type FailureReason =
  | 'CustomerNotAvailable'
  | 'ItemsNotReady'
  | 'WrongOrInaccessibleAddress'
  | 'AccessProblem'
  | 'Other'

const failureReasons: Array<{ value: FailureReason; label: string }> = [
  { value: 'CustomerNotAvailable', label: 'Customer not available' },
  { value: 'ItemsNotReady', label: 'Items not ready' },
  { value: 'WrongOrInaccessibleAddress', label: 'Wrong or inaccessible address' },
  { value: 'AccessProblem', label: 'Access problem' },
  { value: 'Other', label: 'Other' },
]

async function readActionError(response: Response): Promise<string> {
  try {
    const body = await response.json() as {
      detail?: string
      title?: string
      errors?: Record<string, string[]>
    }
    return body.detail
      ?? body.title
      ?? Object.values(body.errors ?? {}).flat()[0]
      ?? 'Could not update this stop. Refresh the route and try again.'
  } catch {
    return 'Could not update this stop. Refresh the route and try again.'
  }
}

async function loadRoute(apiBaseUrl: string, pickupDate: string): Promise<Route | null> {
  const response = await fetch(
    `${apiBaseUrl}/api/driver/route?date=${pickupDate}`,
    { credentials: 'include' },
  )
  if (response.status === 404) return null
  if (!response.ok) {
    throw new Error('Could not load your route. Please try again.')
  }
  return await response.json() as Route
}

function getDirectionsUrl(stop: RouteStop): string {
  const hasCoordinates = Number.isFinite(stop.latitude) && Number.isFinite(stop.longitude)
  const destination = hasCoordinates
    ? `${stop.latitude},${stop.longitude}`
    : `${stop.address}, ${stop.suburb}`
  const query = new URLSearchParams({
    api: '1',
    destination,
  })
  return `https://www.google.com/maps/dir/?${query.toString()}`
}

function ItemBreakdown({ stop, detailed = false }: { stop: RouteStop; detailed?: boolean }) {
  return (
    <ul aria-label={`Items for ${stop.reference}`} className={detailed
      ? 'driver-route__items driver-route__items--detailed'
      : 'driver-route__items'}>
      {stop.items.map((item, index) => (
        <li key={`${stop.bookingId}-${index}`}>
          {detailed
            ? (
              <>
                <span>Item {index + 1}</span>
                <strong>{item.sizePreset}</strong>
                <span>Weight <strong>{item.weightKg} kg</strong></span>
              </>
            )
            : `${item.sizePreset} — ${item.weightKg} kg`}
        </li>
      ))}
    </ul>
  )
}

function FailureSheet({
  stop,
  open,
  reason,
  note,
  error,
  disabled,
  onOpenChange,
  onReasonChange,
  onNoteChange,
  onSubmit,
}: {
  stop: RouteStop | undefined
  open: boolean
  reason: FailureReason | ''
  note: string
  error: string
  disabled: boolean
  onOpenChange: (open: boolean) => void
  onReasonChange: (reason: FailureReason | '') => void
  onNoteChange: (note: string) => void
  onSubmit: (stop: RouteStop) => void
}) {
  if (!stop) return null

  return (
    <Dialog.Root open={open} onOpenChange={onOpenChange}>
      <Dialog.Portal>
        <Dialog.Overlay className="ui-dialog__overlay" />
        <Dialog.Content className="ui-dialog__content driver-route__failure-sheet">
          <span aria-hidden="true" className="driver-route__sheet-handle" />
          <Dialog.Title className="ui-dialog__title">Why couldn’t you collect?</Dialog.Title>
          <Dialog.Description className="ui-dialog__description">
            Choose the reason for {stop.reference}.
          </Dialog.Description>
          <form
            aria-label={`Mark ${stop.reference} as failed`}
            onSubmit={(event) => {
              event.preventDefault()
              onSubmit(stop)
            }}
          >
            <label>
              Failure reason
              <select
                aria-label="Failure reason"
                value={reason}
                disabled={disabled}
                onChange={(event) => {
                  const value = event.target.value as FailureReason | ''
                  onReasonChange(value)
                  if (value !== 'Other') onNoteChange('')
                }}
              >
                <option value="">Select a reason</option>
                {failureReasons.map((failureReason) => (
                  <option key={failureReason.value} value={failureReason.value}>
                    {failureReason.label}
                  </option>
                ))}
              </select>
            </label>
            {reason === 'Other' && (
              <label>
                Note
                <textarea
                  aria-label="Failure note"
                  maxLength={200}
                  value={note}
                  disabled={disabled}
                  onChange={(event) => onNoteChange(event.target.value)}
                />
              </label>
            )}
            {error && <p className="form-error" role="alert">{error}</p>}
            <div className="driver-route__sheet-actions">
              <Dialog.Close asChild>
                <button disabled={disabled} type="button" className="ui-button--secondary">
                  Cancel
                </button>
              </Dialog.Close>
              <button type="submit" disabled={disabled}>
                Save failure
              </button>
            </div>
          </form>
          <Dialog.Close asChild>
            <button
              aria-label="Close failure reason sheet"
              className="ui-dialog__close"
              disabled={disabled}
              type="button"
            >
              ×
            </button>
          </Dialog.Close>
        </Dialog.Content>
      </Dialog.Portal>
    </Dialog.Root>
  )
}

function RouteProgress({
  vehicleRegistration,
  stopNumber,
  stopCount,
  complete,
}: {
  vehicleRegistration: string
  stopNumber: number
  stopCount: number
  complete: boolean
}) {
  const value = Math.min(stopNumber, stopCount)
  return (
    <header className="driver-route__progress">
      <p className="driver-route__vehicle">Vehicle <strong>{vehicleRegistration}</strong></p>
      <div className="driver-route__progress-label">
        <strong aria-live="polite">
          {complete ? `Route complete · ${stopCount} of ${stopCount}` : `Stop ${value} of ${stopCount}`}
        </strong>
      </div>
      <div
        aria-label="Route progress"
        aria-valuemax={stopCount}
        aria-valuemin={0}
        aria-valuenow={value}
        className="driver-route__progress-track"
        role="progressbar"
      >
        <span style={{ width: `${stopCount === 0 ? 0 : (value / stopCount) * 100}%` }} />
      </div>
    </header>
  )
}

export default function DriverRoute({ apiBaseUrl, stopId }: DriverRouteProps) {
  const [route, setRoute] = useState<Route | null>(null)
  const [loading, setLoading] = useState(true)
  const [error, setError] = useState('')
  const [actionError, setActionError] = useState('')
  const [updatingStop, setUpdatingStop] = useState<string | null>(null)
  const [failingStopId, setFailingStopId] = useState<string | null>(null)
  const [failureReason, setFailureReason] = useState<FailureReason | ''>('')
  const [failureNote, setFailureNote] = useState('')
  const pickupDate = getAucklandDate()

  useEffect(() => {
    let active = true
    loadRoute(apiBaseUrl, pickupDate)
      .then((result) => {
        if (active) setRoute(result)
      })
      .catch((loadError: unknown) => {
        if (active) {
          setError(loadError instanceof Error
            ? loadError.message
            : 'Could not load your route. Please try again.')
        }
      })
      .finally(() => {
        if (active) setLoading(false)
      })

    return () => {
      active = false
    }
  }, [apiBaseUrl, pickupDate])

  async function updateStop(
    stop: RouteStop,
    action: DriverStopAction | 'failed',
    failure?: { reason: FailureReason | ''; note: string },
  ) {
    setUpdatingStop(stop.bookingId)
    setActionError('')
    try {
      const response = await fetch(
        `${apiBaseUrl}/api/driver/route/stops/${stop.bookingId}/${action}?date=${pickupDate}`,
        {
          method: 'POST',
          credentials: 'include',
          ...(failure
            ? {
                headers: { 'Content-Type': 'application/json' },
                body: JSON.stringify({ reason: failure.reason, note: failure.note }),
              }
            : {}),
        },
      )
      if (!response.ok) {
        throw new Error(await readActionError(response))
      }
      setRoute(await loadRoute(apiBaseUrl, pickupDate))
      setFailingStopId(null)
      setFailureReason('')
      setFailureNote('')
    } catch (actionFailure: unknown) {
      setActionError(actionFailure instanceof Error
        ? actionFailure.message
        : 'Could not update this stop. Refresh the route and try again.')
    } finally {
      setUpdatingStop(null)
    }
  }

  if (loading) return <p>Loading your route…</p>
  if (error) return <p className="form-error" role="alert">{error}</p>
  if (!route) return <p role="status">No pickups assigned today</p>

  const nextStopIndex = route.stops.findIndex(
    (stop) => stop.status === 'Assigned' || stop.status === 'En route',
  )
  const visibleStops = stopId
    ? route.stops.filter((stop) => stop.bookingId === stopId)
    : route.stops

  if (stopId && visibleStops.length === 0) {
    return (
      <section className="driver-route" aria-label="Stop details">
        <p role="alert">This stop is not on today's route.</p>
        <a className="driver-route__back" href="/driver">Back to today's route</a>
        <RouteAttribution />
      </section>
    )
  }

  const routeComplete = nextStopIndex === -1
  const detailStop = stopId ? visibleStops[0] : undefined
  const progressStopNumber = detailStop
    ? route.stops.indexOf(detailStop) + 1
    : routeComplete ? route.stops.length : nextStopIndex + 1
  const failedStop = route.stops.find((stop) => stop.bookingId === failingStopId)

  function openFailureSheet(stop: RouteStop) {
    setFailureReason('')
    setFailureNote('')
    setActionError('')
    setFailingStopId(stop.bookingId)
  }

  return (
    <section
      aria-label={stopId ? 'Stop details' : "Today's assigned route"}
      className={stopId ? 'driver-route driver-route--detail' : 'driver-route'}
    >
      {route.stops.length > 0 && (
        <RouteProgress
          vehicleRegistration={route.vehicleRegistration}
          stopNumber={progressStopNumber}
          stopCount={route.stops.length}
          complete={routeComplete && !stopId}
        />
      )}
      {stopId && (
        <a className="driver-route__back" href="/driver">Back to today's route</a>
      )}
      {actionError && !failingStopId && <p className="form-error" role="alert">{actionError}</p>}
      {visibleStops.length === 0
        ? <p role="status">No pickups assigned today</p>
        : detailStop
          ? (
            <>
              <Card as="article" className="driver-route__detail">
                <header className="driver-route__detail-heading">
                  <div>
                    <p className="driver-route__eyebrow">Stop {progressStopNumber}</p>
                    <h2>{detailStop.reference}</h2>
                  </div>
                  <StatusBadge
                    role={detailStop.status === 'Cancelled' ? 'status' : undefined}
                    status={detailStop.status}
                  />
                </header>

                <section aria-labelledby="driver-stop-address" className="driver-route__address-card">
                  <MapPin aria-hidden="true" size={24} />
                  <div>
                    <h3 id="driver-stop-address">Pickup address</h3>
                    <p className="driver-route__street">{detailStop.address}</p>
                    <p>{detailStop.suburb}</p>
                  </div>
                </section>

                <section aria-labelledby="driver-stop-access" className="driver-route__access">
                  <h3 id="driver-stop-access">Access notes</h3>
                  <p>{detailStop.accessNotes || 'None provided'}</p>
                </section>

                <div className="driver-route__detail-groups">
                  <section aria-labelledby="driver-stop-slot" className="driver-route__detail-group">
                    <h3 id="driver-stop-slot"><Clock3 aria-hidden="true" size={20} /> Time slot</h3>
                    <p>{detailStop.slot}</p>
                  </section>
                  <section aria-labelledby="driver-stop-items" className="driver-route__detail-group">
                    <h3 id="driver-stop-items">
                      <Package aria-hidden="true" size={20} />
                      Items <span>({detailStop.items.length})</span>
                    </h3>
                    {detailStop.items.length > 0
                      ? <ItemBreakdown detailed stop={detailStop} />
                      : <p>No items listed</p>}
                  </section>
                </div>

                <div className="driver-route__proof-tile">
                  <span className="driver-route__proof-icon">
                    <Camera aria-hidden="true" size={24} />
                  </span>
                  <span>
                    <strong>Proof capture</strong>
                    <span>Camera photo of collected items</span>
                  </span>
                </div>

                {detailStop.status === 'Failed' && detailStop.failureReason && (
                  <section aria-label="Failure details" className="driver-route__failure-details">
                    <h3>Failure details</h3>
                    <p>Failure reason: {detailStop.failureReason}</p>
                    {detailStop.failureNote && <p>Failure note: {detailStop.failureNote}</p>}
                  </section>
                )}
                {detailStop.status === 'En route' && (
                  <button
                    className="ui-button--secondary driver-route__report-failure"
                    disabled={updatingStop !== null}
                    onClick={() => openFailureSheet(detailStop)}
                    type="button"
                  >
                    Mark failed
                  </button>
                )}
              </Card>
              <div aria-label="Stop actions" className="driver-route__action-bar">
                <a className="driver-route__navigate" href={getDirectionsUrl(detailStop)}>
                  <Navigation aria-hidden="true" size={20} />
                  Navigate
                </a>
                {detailStop.status === 'Assigned' && (
                  <button
                    disabled={updatingStop !== null}
                    onClick={() => updateStop(detailStop, 'start')}
                    type="button"
                  >
                    Start
                  </button>
                )}
                {detailStop.status === 'En route' && (
                  <button
                    disabled={updatingStop !== null}
                    onClick={() => updateStop(detailStop, detailStop.arrivedAt ? 'collect' : 'arrive')}
                    type="button"
                  >
                    {detailStop.arrivedAt ? 'Collected' : 'Arrived'}
                  </button>
                )}
              </div>
            </>
          )
          : (
            <RouteTimeline
              label="Today's route stops"
              items={route.stops.map((stop, index) => (
                {
                  id: stop.bookingId,
                  number: index + 1,
                  complete: stop.status === 'Collected',
                  active: index === nextStopIndex,
                  label: (
                    <Card
                      as="article"
                      className={[
                        'driver-route__stop',
                        index === nextStopIndex ? 'driver-route__stop--active' : '',
                        stop.status === 'Collected' ? 'driver-route__stop--complete' : '',
                      ].filter(Boolean).join(' ')}
                    >
                      <header className="driver-route__stop-heading">
                        <div>
                          <p className="driver-route__eyebrow">Stop {index + 1}</p>
                          <h2>{stop.reference}</h2>
                        </div>
                        <StatusBadge
                          role={stop.status === 'Cancelled' ? 'status' : undefined}
                          status={stop.status}
                        />
                      </header>
                      {index === nextStopIndex && (
                        <p className="driver-route__current" role="status">
                          {stop.status === 'En route' ? 'Current stop' : 'Next stop'}
                        </p>
                      )}
                      <p className="driver-route__address">
                        <MapPin aria-hidden="true" size={20} />
                        Address: {stop.address} — {stop.suburb}
                      </p>
                      <p className="driver-route__slot">Time slot: {stop.slot}</p>
                      <p className="driver-route__access-note">
                        Access notes: {stop.accessNotes || 'None provided'}
                      </p>
                      <p className="driver-route__item-count">
                        {stop.items.length} {stop.items.length === 1 ? 'item' : 'items'}
                      </p>
                      <ItemBreakdown stop={stop} />
                      <a
                        className="driver-route__details"
                        href={`/driver/stops/${encodeURIComponent(stop.bookingId)}`}
                      >
                        View stop
                      </a>
                      <a className="driver-route__navigate" href={getDirectionsUrl(stop)}>
                        <Navigation aria-hidden="true" size={20} />
                        Navigate
                      </a>
                      {stop.status === 'Assigned' && (
                        <button
                          disabled={updatingStop !== null}
                          onClick={() => updateStop(stop, 'start')}
                          type="button"
                        >
                          Start
                        </button>
                      )}
                      {stop.status === 'En route' && (
                        <>
                          {stop.arrivedAt
                            ? (
                              <p role="status">
                                Arrived at {new Date(stop.arrivedAt).toLocaleTimeString('en-NZ', {
                                  timeZone: 'Pacific/Auckland',
                                  hour: 'numeric',
                                  minute: '2-digit',
                                })}
                              </p>
                            )
                            : (
                              <button
                                disabled={updatingStop !== null}
                                onClick={() => updateStop(stop, 'arrive')}
                                type="button"
                              >
                                Arrived
                              </button>
                            )}
                          <button
                            disabled={updatingStop !== null}
                            onClick={() => updateStop(stop, 'collect')}
                            type="button"
                          >
                            Collected
                          </button>
                          <button
                            className="ui-button--secondary"
                            disabled={updatingStop !== null}
                            onClick={() => openFailureSheet(stop)}
                            type="button"
                          >
                            Mark failed
                          </button>
                        </>
                      )}
                      {stop.status === 'Failed' && stop.failureReason && (
                        <div className="driver-route__failure-details">
                          <p>Failure reason: {stop.failureReason}</p>
                          {stop.failureNote && <p>Failure note: {stop.failureNote}</p>}
                        </div>
                      )}
                    </Card>
                  ),
                }
              ))}
            />
          )}
      <RouteAttribution />
      <FailureSheet
        stop={failedStop}
        open={failingStopId !== null}
        reason={failureReason}
        note={failureNote}
        error={actionError}
        disabled={updatingStop !== null}
        onOpenChange={(open) => {
          if (!open) setFailingStopId(null)
        }}
        onReasonChange={setFailureReason}
        onNoteChange={setFailureNote}
        onSubmit={(stop) => {
          void updateStop(stop, 'failed', {
            reason: failureReason,
            note: failureNote,
          })
        }}
      />
    </section>
  )
}
