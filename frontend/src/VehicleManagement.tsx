import { useEffect, useState, type FormEvent } from 'react'
import Button from './ui/Button'
import EmptyState from './ui/EmptyState'
import { VanIllustration } from './ui/Illustrations'

type Vehicle = {
  id: string
  registration: string
  maxLoadKg: number
  cargoVolumeM3: number
  isAvailable: boolean
}

type Fields = {
  registration: string
  maxLoadKg: string
  cargoVolumeM3: string
  isAvailable: boolean
}

type FieldErrors = Record<string, string[]>

type VehicleManagementProps = {
  apiBaseUrl: string
}

const emptyFields: Fields = {
  registration: '',
  maxLoadKg: '',
  cargoVolumeM3: '',
  isAvailable: true,
}

async function fetchVehicles(apiBaseUrl: string): Promise<Vehicle[]> {
  const response = await fetch(`${apiBaseUrl}/api/coordinator/vehicles`, {
    credentials: 'include',
  })
  if (!response.ok) {
    throw new Error('Could not load vehicles. Please try again.')
  }

  return await response.json() as Vehicle[]
}

export default function VehicleManagement({ apiBaseUrl }: VehicleManagementProps) {
  const [vehicles, setVehicles] = useState<Vehicle[]>([])
  const [fields, setFields] = useState<Fields>(emptyFields)
  const [editingVehicleId, setEditingVehicleId] = useState<string | null>(null)
  const [errors, setErrors] = useState<FieldErrors>({})
  const [formError, setFormError] = useState('')
  const [loadError, setLoadError] = useState('')
  const [loading, setLoading] = useState(true)
  const [submitting, setSubmitting] = useState(false)

  useEffect(() => {
    let active = true
    fetchVehicles(apiBaseUrl)
      .then((loadedVehicles) => {
        if (active) setVehicles(loadedVehicles)
      })
      .catch(() => {
        if (active) setLoadError('Could not load vehicles. Please try again.')
      })
      .finally(() => {
        if (active) setLoading(false)
      })
    return () => {
      active = false
    }
  }, [apiBaseUrl])

  function updateField(field: keyof Fields, value: string | boolean) {
    setFields((current) => ({ ...current, [field]: value }))
    setErrors((current) => {
      const remaining = { ...current }
      delete remaining[field]
      return remaining
    })
    setFormError('')
  }

  function editVehicle(vehicle: Vehicle) {
    setEditingVehicleId(vehicle.id)
    setFields({
      registration: vehicle.registration,
      maxLoadKg: String(vehicle.maxLoadKg),
      cargoVolumeM3: String(vehicle.cargoVolumeM3),
      isAvailable: vehicle.isAvailable,
    })
    setErrors({})
    setFormError('')
  }

  function cancelEdit() {
    setEditingVehicleId(null)
    setFields(emptyFields)
    setErrors({})
    setFormError('')
  }

  async function submitVehicle(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    setErrors({})
    setFormError('')

    const validationErrors: FieldErrors = {}
    if (!fields.registration.trim()) {
      validationErrors.registration = ['Registration is required.']
    }
    if (!fields.maxLoadKg || Number(fields.maxLoadKg) <= 0) {
      validationErrors.maxLoadKg = ['Load must be greater than 0.']
    }
    if (!fields.cargoVolumeM3 || Number(fields.cargoVolumeM3) <= 0) {
      validationErrors.cargoVolumeM3 = ['Cargo volume must be greater than 0.']
    }
    if (Object.keys(validationErrors).length > 0) {
      setErrors(validationErrors)
      return
    }

    const isEditing = editingVehicleId !== null
    const url = isEditing
      ? `${apiBaseUrl}/api/coordinator/vehicles/${editingVehicleId}`
      : `${apiBaseUrl}/api/coordinator/vehicles`
    setSubmitting(true)
    try {
      const response = await fetch(url, {
        method: isEditing ? 'PUT' : 'POST',
        credentials: 'include',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({
          registration: fields.registration,
          maxLoadKg: Number(fields.maxLoadKg),
          cargoVolumeM3: Number(fields.cargoVolumeM3),
          ...(isEditing ? { isAvailable: fields.isAvailable } : {}),
        }),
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
          setFormError(problem.detail ?? problem.title ?? 'Vehicle could not be saved.')
        }
        return
      }

      setEditingVehicleId(null)
      setFields(emptyFields)
      try {
        setVehicles(await fetchVehicles(apiBaseUrl))
        setLoadError('')
      } catch {
        setLoadError('Vehicle was saved, but the list could not be refreshed.')
      }
    } catch {
      setFormError('Could not save the vehicle. Please try again.')
    } finally {
      setSubmitting(false)
    }
  }

  return (
    <section aria-labelledby="vehicles-heading">
      <h2 id="vehicles-heading">Manage vehicles</h2>
      <form
        aria-label={editingVehicleId ? 'Edit vehicle' : 'Add vehicle'}
        className="form-card"
        noValidate
        onSubmit={submitVehicle}
      >
        <label>
          Registration
          <input
            maxLength={20}
            name="registration"
            required
            value={fields.registration}
            aria-invalid={Boolean(errors.registration)}
            aria-describedby={errors.registration ? 'vehicle-registration-error' : undefined}
            onChange={(event) => updateField('registration', event.target.value)}
          />
        </label>
        {errors.registration && (
          <p className="field-error" id="vehicle-registration-error">{errors.registration[0]}</p>
        )}

        <label>
          Maximum load (kg)
          <input
            min="0.01"
            name="maxLoadKg"
            required
            step="0.01"
            type="number"
            value={fields.maxLoadKg}
            aria-invalid={Boolean(errors.maxLoadKg)}
            aria-describedby={errors.maxLoadKg ? 'vehicle-load-error' : undefined}
            onChange={(event) => updateField('maxLoadKg', event.target.value)}
          />
        </label>
        {errors.maxLoadKg && (
          <p className="field-error" id="vehicle-load-error">{errors.maxLoadKg[0]}</p>
        )}

        <label>
          Cargo volume (m³)
          <input
            min="0.001"
            name="cargoVolumeM3"
            required
            step="0.001"
            type="number"
            value={fields.cargoVolumeM3}
            aria-invalid={Boolean(errors.cargoVolumeM3)}
            aria-describedby={errors.cargoVolumeM3 ? 'vehicle-volume-error' : undefined}
            onChange={(event) => updateField('cargoVolumeM3', event.target.value)}
          />
        </label>
        {errors.cargoVolumeM3 && (
          <p className="field-error" id="vehicle-volume-error">{errors.cargoVolumeM3[0]}</p>
        )}

        {editingVehicleId && (
          <label>
            <input
              checked={fields.isAvailable}
              name="isAvailable"
              type="checkbox"
              onChange={(event) => updateField('isAvailable', event.target.checked)}
            />
            Available for assignment and planning
          </label>
        )}

        {formError && <p className="form-error" role="alert">{formError}</p>}
        <div className="form-card__actions">
          <Button disabled={submitting} type="submit">
            {submitting ? 'Saving vehicle…' : editingVehicleId ? 'Save vehicle' : 'Add vehicle'}
          </Button>
          {editingVehicleId && (
            <Button disabled={submitting} type="button" variant="secondary" onClick={cancelEdit}>
              Cancel edit
            </Button>
          )}
        </div>
      </form>

      <h3>Vehicle list</h3>
      {loading && <p>Loading vehicles…</p>}
      {loadError && <p className="form-error" role="alert">{loadError}</p>}
      {!loading && !loadError && vehicles.length === 0 && <EmptyState illustration={<VanIllustration />} message="No vehicles yet." />}
      {vehicles.length > 0 && (
        <div className="data-table-wrap">
          <table aria-label="Vehicle list" className="data-table data-table--stacked">
            <thead>
              <tr>
                <th scope="col">Registration</th>
                <th scope="col">Maximum load</th>
                <th scope="col">Cargo volume</th>
                <th scope="col">Availability</th>
                <th scope="col">Actions</th>
              </tr>
            </thead>
            <tbody>
              {vehicles.map((vehicle) => (
                <tr key={vehicle.id}>
                  <td data-label="Registration"><strong>{vehicle.registration}</strong></td>
                  <td data-label="Maximum load">{vehicle.maxLoadKg} kg</td>
                  <td data-label="Cargo volume">{vehicle.cargoVolumeM3} m³</td>
                  <td data-label="Availability">
                    <span
                      className={vehicle.isAvailable
                        ? 'availability availability--yes'
                        : 'availability availability--no'}
                    >
                      {vehicle.isAvailable ? 'Available' : 'Unavailable'}
                    </span>
                  </td>
                  <td data-label="Actions">
                    <Button type="button" variant="secondary" onClick={() => editVehicle(vehicle)}>
                      Edit {vehicle.registration}
                    </Button>
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}
    </section>
  )
}
