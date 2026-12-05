import { CircleAlert, PackageX, Route as RouteIcon } from 'lucide-react'
import { useEffect, useState } from 'react'
import { getAucklandDate } from './aucklandDate'
import Avatar from './ui/Avatar'
import Card from './ui/Card'
import ProgressBar from './ui/ProgressBar'
import RouteAttribution from './ui/RouteAttribution'
import SkeletonRows from './ui/SkeletonRows'
import StatCard from './ui/StatCard'
import StatusBadge from './ui/StatusBadge'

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

const finishedStatuses = ['Collected', 'Failed']
const openStatuses = ['Assigned', 'En route']

function countFinished(stops: DashboardStop[]): number {
  return stops.filter((stop) => finishedStatuses.includes(stop.status)).length
}

// Started means at least one stop has moved past Assigned; open means a stop is still to do.
function isInProgress(route: DashboardRoute): boolean {
  const started = route.stops.some((stop) => stop.status !== 'Assigned')
  const open = route.stops.some((stop) => openStatuses.includes(stop.status))
  return started && open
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
        <h2 id="coordinator-dashboard-heading">Today’s routes</h2>
        <p>Pickup statuses refresh automatically every 30 seconds.</p>
      </header>
      {error && <p className="form-error" role="alert">{error}</p>}
      {loading && <SkeletonRows label="Loading today’s routes…" rows={4} />}
      {!loading && !error && routes.length === 0 && <p>No routes today</p>}
      {lastUpdated && (
        <p className="coordinator-dashboard__updated" role="status" aria-live="polite">
          Last updated at {displayTime(lastUpdated)}
        </p>
      )}
      {!loading && !error && routes.length > 0 && (
        <div aria-label="Today at a glance" className="coordinator-dashboard__stats" role="group">
          <StatCard
            icon={<CircleAlert size={20} />}
            label="Routes needing attention"
            number={routes.filter((route) =>
              route.stops.some((stop) => stop.status === 'Failed')).length}
          />
          <StatCard
            icon={<PackageX size={20} />}
            label="Failed pickups"
            number={routes.reduce((total, route) =>
              total + route.stops.filter((stop) => stop.status === 'Failed').length, 0)}
          />
          <StatCard
            icon={<RouteIcon size={20} />}
            label="Routes in progress"
            number={routes.filter(isInProgress).length}
          />
        </div>
      )}
      <div className="coordinator-dashboard__routes">
        {routes.map((route) => (
          <Card as="article" className="coordinator-dashboard__route" key={route.id}>
            <header>
              <div className="coordinator-dashboard__driver">
                <Avatar name={route.driverName} />
                <div>
                  <h3>{route.driverName}</h3>
                  <p>Vehicle {route.vehicleRegistration}</p>
                </div>
              </div>
              <strong>{route.stops.length} {route.stops.length === 1 ? 'pickup' : 'pickups'}</strong>
            </header>
            <div className="coordinator-dashboard__progress">
              <ProgressBar
                label={`${route.driverName} route progress`}
                max={route.stops.length}
                value={countFinished(route.stops)}
              />
              <p>{countFinished(route.stops)} of {route.stops.length} stops done</p>
            </div>
            <dl className="coordinator-dashboard__counts" aria-label="Pickup counts by status">
              {getStatusCounts(route.stops).map(([status, count]) => (
                <div key={status}>
                  <StatusBadge as="dt" status={status} />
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
                  <StatusBadge status={stop.status} />
                  {stop.status === 'Failed' && (
                    <p className="coordinator-dashboard__failure">
                      Failure reason: {stop.failureReason || 'Reason not provided'}
                      {stop.failureNote && ` — ${stop.failureNote}`}
                    </p>
                  )}
                </li>
              ))}
            </ul>
          </Card>
        ))}
      </div>
      <RouteAttribution />
    </section>
  )
}
