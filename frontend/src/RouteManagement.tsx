import { useEffect, useMemo, useState } from 'react'
import { getAucklandDate } from './aucklandDate'

type Pickup = {
  id: string
  reference: string
  pickupDate: string
  slot: string
  suburb: string
  weightKg: number
  volumeM3: number
}

type Driver = {
  driverId: string
  driverName: string
  vehicleId: string
  vehicleRegistration: string
  maxLoadKg: number
  cargoVolumeM3: number
}

type RouteStop = {
  bookingId: string
  reference: string
  address: string
  accessNotes: string | null
  suburb: string
  slot: string
  status: string
  failureReason: string | null
  failureNote: string | null
  sequenceNumber: number
  items: Array<{ sizePreset: string; weightKg: number }>
}

type Route = {
  id: string
  driverId: string
  driverName: string
  pickupDate: string
  vehicleId: string
  vehicleRegistration: string
  stops: RouteStop[]
}

type RouteManagementProps = {
  apiBaseUrl: string
}

async function responseError(response: Response, fallback: string): Promise<string> {
  try {
    const body = await response.json() as {
      detail?: string
      title?: string
      errors?: Record<string, string[]>
    }
    return body.detail
      ?? body.title
      ?? Object.values(body.errors ?? {}).flat()[0]
      ?? fallback
  } catch {
    return fallback
  }
}

function moveItem(ids: string[], index: number, offset: number): string[] {
  const targetIndex = index + offset
  if (targetIndex < 0 || targetIndex >= ids.length) return ids
  const reordered = [...ids]
  ;[reordered[index], reordered[targetIndex]] = [reordered[targetIndex], reordered[index]]
  return reordered
}

export default function RouteManagement({ apiBaseUrl }: RouteManagementProps) {
  const [pickupDate, setPickupDate] = useState(getAucklandDate)
  const [pickups, setPickups] = useState<Pickup[]>([])
  const [drivers, setDrivers] = useState<Driver[]>([])
  const [routes, setRoutes] = useState<Route[]>([])
  const [driverId, setDriverId] = useState('')
  const [selectedPickupIds, setSelectedPickupIds] = useState<string[]>([])
  const [routeOrderId, setRouteOrderId] = useState<string | null>(null)
  const [reorderedStopIds, setReorderedStopIds] = useState<string[]>([])
  const [loading, setLoading] = useState(true)
  const [saving, setSaving] = useState(false)
  const [error, setError] = useState('')
  const [message, setMessage] = useState('')
  const [refreshVersion, setRefreshVersion] = useState(0)

  useEffect(() => {
    let active = true
    if (!pickupDate) return

    Promise.all([
      fetch(`${apiBaseUrl}/api/coordinator/routes/pickups?date=${pickupDate}`, {
        credentials: 'include',
      }),
      fetch(`${apiBaseUrl}/api/coordinator/routes/drivers?date=${pickupDate}`, {
        credentials: 'include',
      }),
      fetch(`${apiBaseUrl}/api/coordinator/routes?date=${pickupDate}`, {
        credentials: 'include',
      }),
    ])
      .then(async ([pickupResponse, driverResponse, routeResponse]) => {
        for (const [response, fallback] of [
          [pickupResponse, 'Could not load scheduled pickups.'],
          [driverResponse, 'Could not load available drivers.'],
          [routeResponse, 'Could not load assigned routes.'],
        ] as const) {
          if (!response.ok) throw new Error(await responseError(response, fallback))
        }
        return await Promise.all([
          pickupResponse.json() as Promise<Pickup[]>,
          driverResponse.json() as Promise<Driver[]>,
          routeResponse.json() as Promise<Route[]>,
        ])
      })
      .then(([nextPickups, nextDrivers, nextRoutes]) => {
        if (!active) return
        setPickups(nextPickups)
        setDrivers(nextDrivers)
        setRoutes(nextRoutes)
        setSelectedPickupIds([])
        setDriverId((current) =>
          nextDrivers.some((driver) => driver.driverId === current)
            ? current
            : nextDrivers[0]?.driverId ?? '')
      })
      .catch((loadError: unknown) => {
        if (active) {
          setError(loadError instanceof Error
            ? loadError.message
            : 'Could not load route planning data. Please try again.')
        }
      })
      .finally(() => {
        if (active) setLoading(false)
      })

    return () => {
      active = false
    }
  }, [apiBaseUrl, pickupDate, refreshVersion])

  const selectedRoute = useMemo(
    () => routes.find((route) => route.driverId === driverId) ?? null,
    [routes, driverId],
  )
  const routeStopOrder = selectedRoute
    ? routeOrderId === selectedRoute.id
      ? reorderedStopIds
      : selectedRoute.stops.map((stop) => stop.bookingId)
    : []

  function togglePickup(bookingId: string, checked: boolean) {
    setSelectedPickupIds((current) => checked
      ? [...current, bookingId]
      : current.filter((id) => id !== bookingId))
  }

  async function assignPickups() {
    setSaving(true)
    setError('')
    setMessage('')
    try {
      const response = await fetch(`${apiBaseUrl}/api/coordinator/routes`, {
        method: 'POST',
        credentials: 'include',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({
          driverId,
          pickupDate,
          bookingIds: selectedPickupIds,
        }),
      })
      if (!response.ok) {
        throw new Error(await responseError(response, 'Could not assign these pickups.'))
      }

      setSelectedPickupIds([])
      setRouteOrderId(null)
      setReorderedStopIds([])
      setMessage('Pickups assigned and route confirmed.')
      setLoading(true)
      setRefreshVersion((version) => version + 1)
    } catch (saveError) {
      setError(saveError instanceof Error
        ? saveError.message
        : 'Could not assign these pickups. Please try again.')
    } finally {
      setSaving(false)
    }
  }

  async function saveStopOrder() {
    if (!selectedRoute) return
    setSaving(true)
    setError('')
    setMessage('')
    try {
      const response = await fetch(
        `${apiBaseUrl}/api/coordinator/routes/${selectedRoute.id}/stops`,
        {
          method: 'PUT',
          credentials: 'include',
          headers: { 'Content-Type': 'application/json' },
          body: JSON.stringify({ bookingIds: routeStopOrder }),
        },
      )
      if (!response.ok) {
        throw new Error(await responseError(response, 'Could not save the stop order.'))
      }

      setMessage('Route stop order saved.')
      setLoading(true)
      setRefreshVersion((version) => version + 1)
    } catch (saveError) {
      setError(saveError instanceof Error
        ? saveError.message
        : 'Could not save the stop order. Please try again.')
    } finally {
      setSaving(false)
    }
  }

  const pickupById = useMemo(
    () => new Map(pickups.map((pickup) => [pickup.id, pickup])),
    [pickups],
  )

  return (
    <section aria-labelledby="manual-routes-heading">
      <h2 id="manual-routes-heading">Assign pickups and order routes</h2>
      <label>
        Pickup date
        <input
          aria-label="Route pickup date"
          type="date"
          value={pickupDate}
          onChange={(event) => {
            setPickupDate(event.target.value)
            setLoading(true)
            setError('')
            setMessage('')
          }}
        />
      </label>

      {message && <p className="form-success" role="status">{message}</p>}
      {error && <p className="form-error" role="alert">{error}</p>}
      {loading && <p>Loading route planning data…</p>}
      {pickupDate && !loading && !error && (
        <>
          <label>
            Driver and vehicle
            <select
              aria-label="Driver and vehicle"
              value={driverId}
              onChange={(event) => setDriverId(event.target.value)}
            >
              <option value="">Choose an available driver</option>
              {drivers.map((driver) => (
                <option key={driver.driverId} value={driver.driverId}>
                  {driver.driverName} — {driver.vehicleRegistration}
                  {' '}({driver.maxLoadKg} kg, {driver.cargoVolumeM3} m³)
                </option>
              ))}
            </select>
          </label>

          <h3>Scheduled pickups</h3>
          {pickups.length === 0
            ? <p>No scheduled pickups for this date.</p>
            : (
              <ul aria-label="Scheduled pickups for assignment">
                {pickups.map((pickup) => (
                  <li key={pickup.id}>
                    <label>
                      <input
                        checked={selectedPickupIds.includes(pickup.id)}
                        disabled={!driverId || saving}
                        type="checkbox"
                        onChange={(event) => togglePickup(pickup.id, event.target.checked)}
                      />
                      {pickup.reference} — {pickup.suburb}, {pickup.slot}
                      {' '}({pickup.weightKg} kg, {pickup.volumeM3} m³)
                    </label>
                  </li>
                ))}
              </ul>
            )}

          {selectedPickupIds.length > 0 && (
            <div>
              <h4>New stops in assignment order</h4>
              <ol aria-label="New stop order">
                {selectedPickupIds.map((id, index) => {
                  const pickup = pickupById.get(id)
                  return (
                    <li key={id}>
                      {pickup?.reference ?? id}
                      <button
                        aria-label={`Move ${pickup?.reference ?? id} up`}
                        disabled={index === 0 || saving}
                        type="button"
                        onClick={() => setSelectedPickupIds((ids) => moveItem(ids, index, -1))}
                      >
                        Move up
                      </button>
                      <button
                        aria-label={`Move ${pickup?.reference ?? id} down`}
                        disabled={index === selectedPickupIds.length - 1 || saving}
                        type="button"
                        onClick={() => setSelectedPickupIds((ids) => moveItem(ids, index, 1))}
                      >
                        Move down
                      </button>
                    </li>
                  )
                })}
              </ol>
              <button
                disabled={!driverId || saving}
                type="button"
                onClick={() => void assignPickups()}
              >
                {saving ? 'Assigning…' : 'Assign and confirm route'}
              </button>
            </div>
          )}

          {selectedRoute && (
            <div>
              <h3>
                {selectedRoute.driverName}&rsquo;s route — {selectedRoute.vehicleRegistration}
              </h3>
              <ol aria-label="Assigned route stops">
                {routeStopOrder.map((bookingId, index) => {
                  const stop = selectedRoute.stops.find((item) => item.bookingId === bookingId)
                  if (!stop) return null
                  return (
                    <li key={bookingId}>
                      <strong>{stop.reference}</strong> — {stop.address} ({stop.slot})
                      {stop.status === 'Failed' && stop.failureReason && (
                        <p>
                          Failed — {stop.failureReason}
                          {stop.failureNote && `: ${stop.failureNote}`}
                        </p>
                      )}
                      <button
                        aria-label={`Move route stop ${stop.reference} up`}
                        disabled={index === 0 || saving}
                        type="button"
                        onClick={() => {
                          setRouteOrderId(selectedRoute.id)
                          setReorderedStopIds(moveItem(routeStopOrder, index, -1))
                        }}
                      >
                        Move up
                      </button>
                      <button
                        aria-label={`Move route stop ${stop.reference} down`}
                        disabled={index === routeStopOrder.length - 1 || saving}
                        type="button"
                        onClick={() => {
                          setRouteOrderId(selectedRoute.id)
                          setReorderedStopIds(moveItem(routeStopOrder, index, 1))
                        }}
                      >
                        Move down
                      </button>
                    </li>
                  )
                })}
              </ol>
              <button
                disabled={routeStopOrder.length === 0 || saving}
                type="button"
                onClick={() => void saveStopOrder()}
              >
                {saving ? 'Saving…' : 'Save stop order'}
              </button>
            </div>
          )}
        </>
      )}
    </section>
  )
}
