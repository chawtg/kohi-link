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
    latitude?: number | null
    longitude?: number | null
    items: Array<{ sizePreset: string; weightKg: number }>
  }>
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
  const pickupDate = getAucklandDate()

  useEffect(() => {
    let active = true
    fetch(`${apiBaseUrl}/api/driver/route?date=${pickupDate}`, {
      credentials: 'include',
    })
      .then(async (response) => {
        if (response.status === 404) return null
        if (!response.ok) {
          throw new Error('Could not load your route. Please try again.')
        }
        return await response.json() as Route
      })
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

  if (loading) return <p>Loading your route…</p>
  if (error) return <p className="form-error" role="alert">{error}</p>
  if (!route) return <p role="status">No pickups assigned today</p>

  return (
    <section className="driver-route" aria-label="Today's assigned route">
      <p>Vehicle: {route.vehicleRegistration}</p>
      {route.stops.length === 0
        ? <p role="status">No pickups assigned today</p>
        : (
          <ol className="driver-route__stops" aria-label="Today's route stops">
            {route.stops.map((stop) => (
              <li key={stop.bookingId}>
                <article className="driver-route__stop">
                  <h3>{stop.reference}</h3>
                  <p className="driver-route__address">
                    Address: {stop.address} — {stop.suburb}
                  </p>
                  <a className="driver-route__navigate" href={getDirectionsUrl(stop)}>
                    Navigate
                  </a>
                  <p>Time slot: {stop.slot}</p>
                  <p>Access notes: {stop.accessNotes || 'None provided'}</p>
                  <p>{stop.items.length} {stop.items.length === 1 ? 'item' : 'items'}</p>
                  {stop.status === 'Cancelled' && (
                    <p className="driver-route__cancelled" role="status">Cancelled</p>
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
