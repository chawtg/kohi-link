import { useEffect, useState } from 'react'
import { getAucklandDate } from './aucklandDate'

type DashboardStop = {
  bookingId: string
  reference: string
  suburb: string
  status: string
  failureReason: string | null
  failureNote: string | null
}

type DashboardRoute = {
  id: string
  driverName: string
  vehicleRegistration: string
  stops: DashboardStop[]
}

type CoordinatorDashboardProps = {
  apiBaseUrl: string
}

const refreshIntervalMs = 30_000
const pickupStatuses = ['Assigned', 'En route', 'Collected', 'Failed']

function getStatusCounts(stops: DashboardStop[]): Array<[string, number]> {
  const counts = new Map(pickupStatuses.map((status) => [status, 0]))
  for (const stop of stops) {
    counts.set(stop.status, (counts.get(stop.status) ?? 0) + 1)
  }
  return [...counts]
}

function displayTime(date: Date): string {
  return new Intl.DateTimeFormat('en-NZ', {
    hour: 'numeric',
    minute: '2-digit',
    timeZone: 'Pacific/Auckland',
  }).format(date)
}

export default function CoordinatorDashboard({ apiBaseUrl }: CoordinatorDashboardProps) {
  const [routes, setRoutes] = useState<DashboardRoute[]>([])
  const [loading, setLoading] = useState(true)
  const [error, setError] = useState('')
  const [lastUpdated, setLastUpdated] = useState<Date | null>(null)

  useEffect(() => {
    let active = true
    let requestInProgress = false

    async function refreshRoutes() {
      if (requestInProgress) return
      requestInProgress = true
      try {
        const response = await fetch(
          `${apiBaseUrl}/api/coordinator/routes?date=${getAucklandDate()}`,
          { credentials: 'include' },
        )
        if (!response.ok) {
          throw new Error('Could not load today’s routes. Please try again.')
        }
        const nextRoutes = await response.json() as DashboardRoute[]
        if (active) {
          setRoutes(nextRoutes)
          setError('')
          setLastUpdated(new Date())
        }
      } catch (loadError) {
        if (active) {
          setError(loadError instanceof Error
            ? loadError.message
            : 'Could not load today’s routes. Please try again.')
        }
      } finally {
        requestInProgress = false
        if (active) setLoading(false)
      }
    }

    void refreshRoutes()
    const intervalId = window.setInterval(() => void refreshRoutes(), refreshIntervalMs)
    return () => {
      active = false
      window.clearInterval(intervalId)
    }
  }, [apiBaseUrl])

  return (
    <section className="coordinator-dashboard" aria-labelledby="coordinator-dashboard-heading">
      <header className="coordinator-dashboard__header">
        <h3 id="coordinator-dashboard-heading">Today’s routes</h3>
        <p>Pickup statuses refresh automatically every 30 seconds.</p>
      </header>
      {error && <p className="form-error" role="alert">{error}</p>}
      {loading && <p role="status">Loading today’s routes…</p>}
      {!loading && !error && routes.length === 0 && <p>No routes today</p>}
      {lastUpdated && (
        <p className="coordinator-dashboard__updated" role="status" aria-live="polite">
          Last updated at {displayTime(lastUpdated)}
        </p>
      )}
      <div className="coordinator-dashboard__routes">
        {routes.map((route) => (
          <article className="coordinator-dashboard__route" key={route.id}>
            <header>
              <div>
                <h4>{route.driverName}</h4>
                <p>Vehicle {route.vehicleRegistration}</p>
              </div>
              <strong>{route.stops.length} {route.stops.length === 1 ? 'pickup' : 'pickups'}</strong>
            </header>
            <dl className="coordinator-dashboard__counts" aria-label="Pickup counts by status">
              {getStatusCounts(route.stops).map(([status, count]) => (
                <div key={status}>
                  <dt>{status}</dt>
                  <dd>{count}</dd>
                </div>
              ))}
            </dl>
            <ul className="coordinator-dashboard__pickups" aria-label={`${route.driverName} pickups`}>
              {route.stops.map((stop) => (
                <li
                  className={stop.status === 'Failed'
                    ? 'coordinator-dashboard__pickup coordinator-dashboard__pickup--failed'
                    : 'coordinator-dashboard__pickup'}
                  key={stop.bookingId}
                >
                  <div>
                    <strong>{stop.reference}</strong>
                    <span>{stop.suburb}</span>
                  </div>
                  <span className={`coordinator-dashboard__status coordinator-dashboard__status--${stop.status.toLowerCase().replaceAll(' ', '-')}`}>
                    {stop.status}
                  </span>
                  {stop.status === 'Failed' && (
                    <p className="coordinator-dashboard__failure">
                      Failure reason: {stop.failureReason || 'Reason not provided'}
                      {stop.failureNote && ` — ${stop.failureNote}`}
                    </p>
                  )}
                </li>
              ))}
            </ul>
          </article>
        ))}
      </div>
    </section>
  )
}
