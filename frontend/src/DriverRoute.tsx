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
    items: Array<{ sizePreset: string; weightKg: number }>
  }>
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
  if (!route) return <p>No assigned route for today.</p>

  return (
    <section aria-label="Today's assigned route">
      <p>{route.vehicleRegistration}</p>
      {route.stops.length === 0
        ? <p>No stops on your route.</p>
        : (
          <ol aria-label="Today's route stops">
            {route.stops.map((stop) => (
              <li key={stop.bookingId}>
                <article>
                  <h3>{stop.reference}</h3>
                  <p>{stop.address} — {stop.suburb}</p>
                  <p>{stop.slot}</p>
                  {stop.accessNotes && <p>Access notes: {stop.accessNotes}</p>}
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
