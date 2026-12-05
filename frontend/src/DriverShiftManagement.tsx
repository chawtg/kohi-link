import { useEffect, useState, type FormEvent } from 'react'
import Button from './ui/Button'
import EmptyState from './ui/EmptyState'
import { VanIllustration } from './ui/Illustrations'

type Driver = {
  id: string
  name: string
  email: string
}

type Vehicle = {
  id: string
  registration: string
}

type DriverShift = {
  driverId: string
  driverName: string
  shiftDate: string
  startTime: string
  endTime: string
  vehicleId: string
  vehicleRegistration: string
}

type FieldErrors = Record<string, string[]>

type DriverShiftManagementProps = {
  apiBaseUrl: string
}

function getTodayInAuckland() {
  const parts = new Intl.DateTimeFormat('en-CA', {
    timeZone: 'Pacific/Auckland',
    year: 'numeric',
    month: '2-digit',
    day: '2-digit',
  }).formatToParts(new Date())
  const values = Object.fromEntries(parts.map(({ type, value }) => [type, value]))
  return `${values.year}-${values.month}-${values.day}`
}

async function getJson<T>(url: string, errorMessage: string): Promise<T> {
  const response = await fetch(url, { credentials: 'include' })
  if (!response.ok) throw new Error(errorMessage)
  return await response.json() as T
}

export default function DriverShiftManagement({ apiBaseUrl }: DriverShiftManagementProps) {
  const [drivers, setDrivers] = useState<Driver[]>([])
  const [vehicles, setVehicles] = useState<Vehicle[]>([])
  const [shifts, setShifts] = useState<DriverShift[]>([])
  const [date, setDate] = useState(getTodayInAuckland)
  const [driverId, setDriverId] = useState('')
  const [startTime, setStartTime] = useState('09:00')
  const [endTime, setEndTime] = useState('17:00')
  const [vehicleId, setVehicleId] = useState('')
  const [errors, setErrors] = useState<FieldErrors>({})
  const [formError, setFormError] = useState('')
  const [loadError, setLoadError] = useState('')
  const [loading, setLoading] = useState(true)
  const [loadedDayKey, setLoadedDayKey] = useState('')
  const [submitting, setSubmitting] = useState(false)
  const dayKey = `${date}:${driverId}`
  const dayLoading = Boolean(date) && loadedDayKey !== dayKey

  useEffect(() => {
    let active = true
    getJson<Driver[]>(
      `${apiBaseUrl}/api/coordinator/drivers`,
      'Could not load drivers. Please try again.',
    )
      .then((loadedDrivers) => {
        if (active) {
          setDrivers(loadedDrivers)
          setDriverId((current) => current || loadedDrivers[0]?.id || '')
        }
      })
      .catch(() => {
        if (active) setLoadError('Could not load drivers. Please try again.')
      })
      .finally(() => {
        if (active) setLoading(false)
      })
    return () => {
      active = false
    }
  }, [apiBaseUrl])

  useEffect(() => {
    let active = true
    if (!date) return () => { active = false }

    Promise.all([
      getJson<DriverShift[]>(
        `${apiBaseUrl}/api/coordinator/shifts?date=${encodeURIComponent(date)}`,
        'Could not load shifts. Please try again.',
      ),
      driverId
        ? getJson<Vehicle[]>(
          `${apiBaseUrl}/api/coordinator/vehicles/available?date=${encodeURIComponent(date)}`
            + `&driverId=${encodeURIComponent(driverId)}`,
          'Could not load available vehicles. Please try again.',
        )
        : Promise.resolve([]),
    ])
      .then(([loadedShifts, availableVehicles]) => {
        if (active) {
          setShifts(loadedShifts)
          setVehicles(availableVehicles)
          setLoadError('')
          setVehicleId((current) =>
            availableVehicles.some((vehicle) => vehicle.id === current)
              ? current
              : availableVehicles[0]?.id ?? '')
        }
      })
      .catch(() => {
        if (active) setLoadError('Could not load shifts or available vehicles. Please try again.')
      })
      .finally(() => {
        if (active) setLoadedDayKey(dayKey)
      })
    return () => {
      active = false
    }
  }, [apiBaseUrl, date, driverId, dayKey])

  function updateDriver(value: string) {
    setDriverId(value)
    setErrors((current) => {
      const remaining = { ...current }
      delete remaining.driverId
      return remaining
    })
    setFormError('')
  }

  async function submitShift(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    setErrors({})
    setFormError('')
    const validationErrors: FieldErrors = {}
    if (!driverId) validationErrors.driverId = ['Choose a driver.']
    if (!date) validationErrors.shiftDate = ['Choose a date.']
    if (!startTime) validationErrors.startTime = ['Enter a start time.']
    if (!endTime) validationErrors.endTime = ['Enter an end time.']
    if (!vehicleId) validationErrors.vehicleId = ['Choose a vehicle.']
    if (Object.keys(validationErrors).length > 0) {
      setErrors(validationErrors)
      return
    }

    setSubmitting(true)
    try {
      const response = await fetch(`${apiBaseUrl}/api/coordinator/shifts`, {
        method: 'POST',
        credentials: 'include',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({ driverId, shiftDate: date, startTime, endTime, vehicleId }),
      })
      if (!response.ok) {
        const problem = await response.json() as {
          errors?: FieldErrors
          detail?: string
          title?: string
        }
        if (problem.errors) {
          setErrors(problem.errors)
        } else {
          setFormError(problem.detail ?? problem.title ?? 'Shift could not be saved.')
        }
        return
      }

      const [updatedShifts, availableVehicles] = await Promise.all([
        getJson<DriverShift[]>(
          `${apiBaseUrl}/api/coordinator/shifts?date=${encodeURIComponent(date)}`,
          'Shift was saved, but the list could not be refreshed.',
        ),
        getJson<Vehicle[]>(
          `${apiBaseUrl}/api/coordinator/vehicles/available?date=${encodeURIComponent(date)}`
            + `&driverId=${encodeURIComponent(driverId)}`,
          'Shift was saved, but available vehicles could not be refreshed.',
        ),
      ])
      setShifts(updatedShifts)
      setVehicles(availableVehicles)
      setLoadError('')
    } catch {
      setFormError('Could not save or refresh the shift. Please try again.')
    } finally {
      setSubmitting(false)
    }
  }

  return (
    <section aria-labelledby="shifts-heading">
      <h2 id="shifts-heading">Manage driver shifts</h2>
      <form
        aria-label="Set driver shift"
        className="form-card"
        noValidate
        onSubmit={submitShift}
      >
        <label>
          Date
          <input
            name="shiftDate"
            required
            type="date"
            value={date}
            aria-invalid={Boolean(errors.shiftDate)}
            aria-describedby={errors.shiftDate ? 'shift-date-error' : undefined}
            onChange={(event) => setDate(event.target.value)}
          />
        </label>
        {errors.shiftDate && (
          <p className="field-error" id="shift-date-error">{errors.shiftDate[0]}</p>
        )}

        <label>
          Driver
          <select
            name="driverId"
            required
            value={driverId}
            aria-invalid={Boolean(errors.driverId)}
            aria-describedby={errors.driverId ? 'shift-driver-error' : undefined}
            onChange={(event) => updateDriver(event.target.value)}
          >
            <option value="">Choose a driver</option>
            {drivers.map((driver) => (
              <option key={driver.id} value={driver.id}>{driver.name}</option>
            ))}
          </select>
        </label>
        {errors.driverId && (
          <p className="field-error" id="shift-driver-error">{errors.driverId[0]}</p>
        )}

        <label>
          Start time
          <input
            name="startTime"
            required
            type="time"
            value={startTime}
            aria-invalid={Boolean(errors.startTime)}
            aria-describedby={errors.startTime ? 'shift-start-error' : undefined}
            onChange={(event) => setStartTime(event.target.value)}
          />
        </label>
        {errors.startTime && (
          <p className="field-error" id="shift-start-error">{errors.startTime[0]}</p>
        )}

        <label>
          End time
          <input
            name="endTime"
            required
            type="time"
            value={endTime}
            aria-invalid={Boolean(errors.endTime)}
            aria-describedby={errors.endTime ? 'shift-end-error' : undefined}
            onChange={(event) => setEndTime(event.target.value)}
          />
        </label>
        {errors.endTime && (
          <p className="field-error" id="shift-end-error">{errors.endTime[0]}</p>
        )}

        <label>
          Vehicle
          <select
            name="vehicleId"
            required
            value={vehicleId}
            aria-invalid={Boolean(errors.vehicleId)}
            aria-describedby={errors.vehicleId ? 'shift-vehicle-error' : undefined}
            onChange={(event) => setVehicleId(event.target.value)}
          >
            <option value="">Choose a vehicle</option>
            {vehicles.map((vehicle) => (
              <option key={vehicle.id} value={vehicle.id}>{vehicle.registration}</option>
            ))}
          </select>
        </label>
        {errors.vehicleId && (
          <p className="field-error" id="shift-vehicle-error">{errors.vehicleId[0]}</p>
        )}

        {formError && <p className="form-error" role="alert">{formError}</p>}
        <Button disabled={submitting || loading || dayLoading} type="submit">
          {submitting ? 'Saving shift…' : 'Save shift'}
        </Button>
      </form>

      <h3>Drivers working on {date || 'the selected date'}</h3>
      {(loading || dayLoading) && <p>Loading shifts…</p>}
      {loadError && <p className="form-error" role="alert">{loadError}</p>}
      {!loading && !loadError && shifts.length === 0 && (
        <EmptyState
          illustration={<VanIllustration />}
          message="No drivers scheduled for this date."
        />
      )}
      {shifts.length > 0 && (
        <div className="data-table-wrap">
          <table aria-label="Scheduled drivers" className="data-table data-table--stacked">
            <thead>
              <tr>
                <th scope="col">Driver</th>
                <th scope="col">Shift</th>
                <th scope="col">Vehicle registration</th>
              </tr>
            </thead>
            <tbody>
              {shifts.map((shift) => (
                <tr key={shift.driverId}>
                  <td data-label="Driver">{shift.driverName}</td>
                  <td data-label="Shift">
                    {shift.startTime.slice(0, 5)} to {shift.endTime.slice(0, 5)}
                  </td>
                  <td data-label="Vehicle">{shift.vehicleRegistration}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}
    </section>
  )
}
