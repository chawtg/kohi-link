import { useEffect, useState } from 'react'
import { getAucklandDate } from './aucklandDate'

type DriverRouteProps = {
  apiBaseUrl: string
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
    latitude?: number | null
    longitude?: number | null
    items: Array<{ sizePreset: string; weightKg: number }>
  }>
}

type DriverStopAction = 'start' | 'arrive' | 'collect'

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

function getDirectionsUrl(stop: Route['stops'][number]): string {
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

export default function DriverRoute({ apiBaseUrl }: DriverRouteProps) {
  const [route, setRoute] = useState<Route | null>(null)
  const [loading, setLoading] = useState(true)
  const [error, setError] = useState('')
  const [actionError, setActionError] = useState('')
  const [updatingStop, setUpdatingStop] = useState<string | null>(null)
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
    stop: Route['stops'][number],
    action: DriverStopAction,
  ) {
    setUpdatingStop(stop.bookingId)
    setActionError('')
    try {
      const response = await fetch(
        `${apiBaseUrl}/api/driver/route/stops/${stop.bookingId}/${action}?date=${pickupDate}`,
        { method: 'POST', credentials: 'include' },
      )
      if (!response.ok) {
        throw new Error('Could not update this stop. Refresh the route and try again.')
      }
      setRoute(await loadRoute(apiBaseUrl, pickupDate))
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

  return (
    <section className="driver-route" aria-label="Today's assigned route">
      <p>Vehicle: {route.vehicleRegistration}</p>
      {actionError && <p className="form-error" role="alert">{actionError}</p>}
      {route.stops.length === 0
        ? <p role="status">No pickups assigned today</p>
        : (
          <ol className="driver-route__stops" aria-label="Today's route stops">
            {route.stops.map((stop, index) => (
              <li key={stop.bookingId}>
                <article className="driver-route__stop">
                  <h3>{stop.reference}</h3>
                  {index === nextStopIndex && (
                    <p role="status">
                      {stop.status === 'En route' ? 'Current stop' : 'Next stop'}
                    </p>
                  )}
                  <p className="driver-route__address">
                    Address: {stop.address} — {stop.suburb}
                  </p>
                  <a className="driver-route__navigate" href={getDirectionsUrl(stop)}>
                    Navigate
                  </a>
                  <p>Time slot: {stop.slot}</p>
                  <p>Access notes: {stop.accessNotes || 'None provided'}</p>
                  <p>{stop.items.length} {stop.items.length === 1 ? 'item' : 'items'}</p>
                  <p>Status: {stop.status}</p>
                  {stop.status === 'Cancelled' && (
                    <p className="driver-route__cancelled" role="status">Cancelled</p>
                  )}
                  {stop.status === 'Assigned' && (
                    <button
                      type="button"
                      disabled={updatingStop !== null}
                      onClick={() => updateStop(stop, 'start')}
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
                            type="button"
                            disabled={updatingStop !== null}
                            onClick={() => updateStop(stop, 'arrive')}
                          >
                            Arrived
                          </button>
                        )}
                      <button
                        type="button"
                        disabled={updatingStop !== null}
                        onClick={() => updateStop(stop, 'collect')}
                      >
                        Collected
                      </button>
                    </>
                  )}
                  <ul aria-label={`Items for ${stop.reference}`}>
                    {stop.items.map((item, index) => (
                      <li key={`${stop.bookingId}-${index}`}>
                        {item.sizePreset} — {item.weightKg} kg
                      </li>
                    ))}
                  </ul>
                </article>
              </li>
            ))}
          </ol>
        )}
    </section>
  )
}
