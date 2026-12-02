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
  plannedArrivalAt: string | null
  waitingTimeSeconds: number | null
  items: Array<{ sizePreset: string; weightKg: number }>
}

type Route = {
  id: string
  driverId: string
  driverName: string
  pickupDate: string
  vehicleId: string
  vehicleRegistration: string
  status: string
  plannedDepartureAt: string | null
  totalTravelTimeSeconds: number | null
  totalWaitingTimeSeconds: number | null
  totalWeightKg?: number
  totalVolumeM3?: number
  maxLoadKg?: number
  cargoVolumeM3?: number
  stops: RouteStop[]
}

type RouteSuggestion = {
  planningRunId: string
  pickupDate: string
  createdAt: string
  longWaitMinutes: number
  routes: Route[]
  unassigned: Array<{
    bookingId: string
    reference: string
    reason: string
  }>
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

function displayDateTime(dateTime: string): string {
  return new Intl.DateTimeFormat('en-NZ', {
    dateStyle: 'medium',
    timeStyle: 'short',
    timeZone: 'Pacific/Auckland',
  }).format(new Date(dateTime))
}

function displayDuration(seconds: number): string {
  const minutes = Math.round(seconds / 60)
  const hours = Math.floor(minutes / 60)
  const remainingMinutes = minutes % 60
  if (hours === 0) return `${remainingMinutes} min`
  return remainingMinutes === 0 ? `${hours} hr` : `${hours} hr ${remainingMinutes} min`
}

export default function RouteManagement({ apiBaseUrl }: RouteManagementProps) {
  const [pickupDate, setPickupDate] = useState(getAucklandDate)
  const [pickups, setPickups] = useState<Pickup[]>([])
  const [drivers, setDrivers] = useState<Driver[]>([])
  const [routes, setRoutes] = useState<Route[]>([])
  const [suggestion, setSuggestion] = useState<RouteSuggestion | null>(null)
  const [driverId, setDriverId] = useState('')
  const [selectedSuggestionDriverIds, setSelectedSuggestionDriverIds] = useState<string[]>([])
  const [selectedPickupIds, setSelectedPickupIds] = useState<string[]>([])
  const [moveTargetIds, setMoveTargetIds] = useState<Record<string, string>>({})
  const [routeOrderId, setRouteOrderId] = useState<string | null>(null)
  const [reorderedStopIds, setReorderedStopIds] = useState<string[]>([])
  const [loading, setLoading] = useState(true)
  const [saving, setSaving] = useState(false)
  const [suggesting, setSuggesting] = useState(false)
  const [error, setError] = useState('')
  const [loadError, setLoadError] = useState('')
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
      fetch(`${apiBaseUrl}/api/coordinator/routes/suggestion?date=${pickupDate}`, {
        credentials: 'include',
      }),
    ])
      .then(async ([pickupResponse, driverResponse, routeResponse, suggestionResponse]) => {
        for (const [response, fallback] of [
          [pickupResponse, 'Could not load scheduled pickups.'],
          [driverResponse, 'Could not load available drivers.'],
          [routeResponse, 'Could not load assigned routes.'],
        ] as const) {
          if (!response.ok) throw new Error(await responseError(response, fallback))
        }
        if (!suggestionResponse.ok && suggestionResponse.status !== 404) {
          throw new Error(await responseError(
            suggestionResponse,
            'Could not load the route suggestion.',
          ))
        }
        const [nextPickups, nextDrivers, nextRoutes] = await Promise.all([
          pickupResponse.json() as Promise<Pickup[]>,
          driverResponse.json() as Promise<Driver[]>,
          routeResponse.json() as Promise<Route[]>,
        ])
        const nextSuggestion = suggestionResponse.ok
          ? await suggestionResponse.json() as RouteSuggestion
          : null
        return [nextPickups, nextDrivers, nextRoutes, nextSuggestion] as const
      })
      .then(([nextPickups, nextDrivers, nextRoutes, nextSuggestion]) => {
        if (!active) return
        setLoadError('')
        setPickups(nextPickups)
        setDrivers(nextDrivers)
        setRoutes(nextRoutes)
        setSuggestion(nextSuggestion)
        setMoveTargetIds({})
        const availableForSuggestion = nextDrivers.filter((driver) =>
          !nextRoutes.some((route) => route.driverId === driver.driverId))
        setSelectedSuggestionDriverIds(availableForSuggestion.length <= 3
          ? availableForSuggestion.map((driver) => driver.driverId)
          : [])
        setSelectedPickupIds([])
        const routeManagementDrivers = nextDrivers.filter((driver) =>
          nextRoutes.some((route) => route.driverId === driver.driverId)
          || !nextSuggestion?.routes.some((route) => route.driverId === driver.driverId))
        setDriverId((current) =>
          routeManagementDrivers.some((driver) => driver.driverId === current)
            ? current
            : routeManagementDrivers[0]?.driverId ?? '')
      })
      .catch((loadError: unknown) => {
        if (active) {
          setLoadError(loadError instanceof Error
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

  async function suggestRoutes() {
    const availableForSuggestion = drivers.filter((driver) =>
      !routes.some((route) => route.driverId === driver.driverId))
    const driverIds = availableForSuggestion.length > 3
      ? selectedSuggestionDriverIds
      : availableForSuggestion.map((driver) => driver.driverId)
    setSuggesting(true)
    setError('')
    setMessage('')
    try {
      const response = await fetch(`${apiBaseUrl}/api/coordinator/routes/suggest`, {
        method: 'POST',
        credentials: 'include',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({ pickupDate, driverIds }),
      })
      if (!response.ok) {
        throw new Error(await responseError(response, 'Could not suggest routes.'))
      }

      setSuggestion(await response.json() as RouteSuggestion)
      setMoveTargetIds({})
      setMessage('Route suggestion ready for review.')
      setLoading(true)
      setRefreshVersion((version) => version + 1)
    } catch (suggestionError) {
      setError(suggestionError instanceof Error
        ? suggestionError.message
        : 'Could not suggest routes. Please try again.')
    } finally {
      setSuggesting(false)
    }
  }

  async function moveSuggestedStop(
    bookingId: string,
    sourceRouteId: string | null,
    targetRouteId: string,
  ) {
    if (!suggestion || !targetRouteId) return
    setSaving(true)
    setError('')
    setMessage('')
    try {
      const response = await fetch(
        `${apiBaseUrl}/api/coordinator/routes/suggestion/${suggestion.planningRunId}`
          + `/stops/${bookingId}/move`,
        {
          method: 'POST',
          credentials: 'include',
          headers: { 'Content-Type': 'application/json' },
          body: JSON.stringify({ sourceRouteId, targetRouteId }),
        },
      )
      if (!response.ok) {
        throw new Error(await responseError(response, 'Could not move this pickup.'))
      }

      setSuggestion(await response.json() as RouteSuggestion)
      setMessage('Pickup moved and route times recalculated.')
    } catch (moveError) {
      setError(moveError instanceof Error
        ? moveError.message
        : 'Could not move this pickup. Please try again.')
    } finally {
      setSaving(false)
    }
  }

  async function approveRoute(route: Route) {
    setSaving(true)
    setError('')
    setMessage('')
    try {
      const response = await fetch(
        `${apiBaseUrl}/api/coordinator/routes/${route.id}/approve`,
        {
          method: 'POST',
          credentials: 'include',
        },
      )
      if (!response.ok) {
        throw new Error(await responseError(response, 'Could not approve this route.'))
      }

      setMessage(`${route.driverName}'s route approved.`)
      setLoading(true)
      setRefreshVersion((version) => version + 1)
    } catch (approvalError) {
      setError(approvalError instanceof Error
        ? approvalError.message
        : 'Could not approve this route. Please try again.')
    } finally {
      setSaving(false)
    }
  }

  function toggleSuggestionDriver(driverId: string, checked: boolean) {
    setSelectedSuggestionDriverIds((current) => {
      if (checked) {
        return current.length >= 3 || current.includes(driverId)
          ? current
          : [...current, driverId]
      }
      return current.filter((id) => id !== driverId)
    })
  }

  const pickupById = useMemo(
    () => new Map(pickups.map((pickup) => [pickup.id, pickup])),
    [pickups],
  )
  const suggestionDrivers = drivers.filter((driver) =>
    !routes.some((route) => route.driverId === driver.driverId))
  const routeManagementDrivers = drivers.filter((driver) =>
    routes.some((route) => route.driverId === driver.driverId)
    || !suggestion?.routes.some((route) => route.driverId === driver.driverId))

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
            setLoadError('')
            setMessage('')
          }}
        />
      </label>

      {message && <p className="form-success" role="status">{message}</p>}
      {error && <p className="form-error" role="alert">{error}</p>}
      {loadError && <p className="form-error" role="alert">{loadError}</p>}
      {loading && <p>Loading route planning data…</p>}
      {pickupDate && !loading && !loadError && (
        <>
          <section aria-labelledby="suggest-routes-heading">
            <h3 id="suggest-routes-heading">Suggest routes</h3>
            {suggestionDrivers.length === 0
              ? <p>No available drivers</p>
              : (
                <>
                  {suggestionDrivers.length > 3 && (
                    <fieldset>
                      <legend>Choose up to 3 drivers</legend>
                      {suggestionDrivers.map((driver) => (
                        <label key={driver.driverId}>
                          <input
                            checked={selectedSuggestionDriverIds.includes(driver.driverId)}
                            disabled={
                              suggesting
                              || (!selectedSuggestionDriverIds.includes(driver.driverId)
                                && selectedSuggestionDriverIds.length >= 3)
                            }
                            type="checkbox"
                            onChange={(event) =>
                              toggleSuggestionDriver(driver.driverId, event.target.checked)}
                          />
                          {driver.driverName} — {driver.vehicleRegistration}
                        </label>
                      ))}
                    </fieldset>
                  )}
                  <button
                    disabled={suggesting || (suggestionDrivers.length > 3
                      && selectedSuggestionDriverIds.length === 0)}
                    type="button"
                    onClick={() => void suggestRoutes()}
                  >
                    {suggesting ? 'Suggesting routes…' : 'Suggest routes'}
                  </button>
                </>
              )}
          </section>

          {suggestion && (
            <section aria-labelledby="suggested-routes-heading">
              <h3 id="suggested-routes-heading">Suggested routes — draft</h3>
              {suggestion.routes.length === 0 && suggestion.unassigned.length === 0
                ? <p>No routes or unassigned pickups in this suggestion.</p>
                : null}
              {suggestion.routes.map((route) => (
                <article key={route.id}>
                  <h4>{route.driverName}&rsquo;s route — {route.vehicleRegistration}</h4>
                  {route.totalWeightKg !== undefined && route.maxLoadKg !== undefined && (
                    <p>
                      Weight: {route.totalWeightKg} / {route.maxLoadKg} kg
                      {route.totalWeightKg > route.maxLoadKg
                        ? ` — Exceeds by ${Number(
                          (route.totalWeightKg - route.maxLoadKg).toFixed(2),
                        )} kg`
                        : ''}
                    </p>
                  )}
                  {route.totalVolumeM3 !== undefined && route.cargoVolumeM3 !== undefined && (
                    <p>
                      Volume: {route.totalVolumeM3} / {route.cargoVolumeM3} m³
                      {route.totalVolumeM3 > route.cargoVolumeM3
                        ? ` — Exceeds by ${Number(
                          (route.totalVolumeM3 - route.cargoVolumeM3).toFixed(6),
                        )} m³`
                        : ''}
                    </p>
                  )}
                  {route.plannedDepartureAt && (
                    <p>Planned depot departure: {displayDateTime(route.plannedDepartureAt)}</p>
                  )}
                  {route.totalTravelTimeSeconds !== null && (
                    <p>
                      Estimated travel time: {displayDuration(route.totalTravelTimeSeconds)}
                      {route.totalWaitingTimeSeconds !== null
                        ? ` · Total waiting: ${displayDuration(route.totalWaitingTimeSeconds)}`
                        : ''}
                    </p>
                  )}
                  <ol aria-label={`${route.driverName} suggested stops`}>
                    {route.stops.map((stop) => (
                      <li key={stop.bookingId}>
                        <strong>{stop.reference}</strong> — {stop.address} ({stop.slot})
                        {stop.plannedArrivalAt && (
                          <p>Planned arrival: {displayDateTime(stop.plannedArrivalAt)}</p>
                        )}
                        {stop.waitingTimeSeconds !== null && (
                          <p className={stop.waitingTimeSeconds > suggestion.longWaitMinutes * 60
                            ? 'long-wait'
                            : undefined}>
                            Waiting time: {displayDuration(stop.waitingTimeSeconds)}
                            {stop.waitingTimeSeconds > suggestion.longWaitMinutes * 60
                              ? ' — Long wait'
                              : ''}
                          </p>
                        )}
                        {suggestion.routes.some(otherRoute => otherRoute.id !== route.id) && (
                          <div>
                            <label>
                              Move to route
                              <select
                                aria-label={`Move ${stop.reference} to route`}
                                value={moveTargetIds[stop.bookingId]
                                  ?? suggestion.routes.find(
                                    otherRoute => otherRoute.id !== route.id,
                                  )?.id
                                  ?? ''}
                                onChange={(event) => setMoveTargetIds(current => ({
                                  ...current,
                                  [stop.bookingId]: event.target.value,
                                }))}
                              >
                                {suggestion.routes
                                  .filter(otherRoute => otherRoute.id !== route.id)
                                  .map(otherRoute => (
                                    <option key={otherRoute.id} value={otherRoute.id}>
                                      {otherRoute.driverName}
                                    </option>
                                  ))}
                              </select>
                            </label>
                            <button
                              disabled={saving}
                              type="button"
                              onClick={() => void moveSuggestedStop(
                                stop.bookingId,
                                route.id,
                                moveTargetIds[stop.bookingId]
                                  ?? suggestion.routes.find(
                                    otherRoute => otherRoute.id !== route.id,
                                  )?.id
                                  ?? '',
                              )}
                            >
                              Move pickup
                            </button>
                          </div>
                        )}
                      </li>
                    ))}
                  </ol>
                  <button
                    disabled={saving}
                    type="button"
                    onClick={() => void approveRoute(route)}
                  >
                    {saving ? 'Saving…' : `Approve ${route.driverName}'s route`}
                  </button>
                </article>
              ))}
              {suggestion.unassigned.length > 0 && (
                <>
                  <h4>Unassigned pickups</h4>
                  <ul aria-label="Unassigned pickups">
                    {suggestion.unassigned.map((pickup) => (
                      <li key={pickup.bookingId}>
                        {pickup.reference} — {pickup.reason}
                        {suggestion.routes.length > 0 && (
                          <div>
                            <label>
                              Move to route
                              <select
                                aria-label={`Move ${pickup.reference} to route`}
                                value={moveTargetIds[pickup.bookingId] ?? suggestion.routes[0].id}
                                onChange={(event) => setMoveTargetIds(current => ({
                                  ...current,
                                  [pickup.bookingId]: event.target.value,
                                }))}
                              >
                                {suggestion.routes.map(route => (
                                  <option key={route.id} value={route.id}>
                                    {route.driverName}
                                  </option>
                                ))}
                              </select>
                            </label>
                            <button
                              disabled={saving}
                              type="button"
                              onClick={() => void moveSuggestedStop(
                                pickup.bookingId,
                                null,
                                moveTargetIds[pickup.bookingId] ?? suggestion.routes[0].id,
                              )}
                            >
                              Move pickup
                            </button>
                          </div>
                        )}
                      </li>
                    ))}
                  </ul>
                </>
              )}
            </section>
          )}

          <label>
            Driver and vehicle
            <select
              aria-label="Driver and vehicle"
              value={driverId}
              onChange={(event) => setDriverId(event.target.value)}
            >
              <option value="">Choose an available driver</option>
              {routeManagementDrivers.map((driver) => (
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
