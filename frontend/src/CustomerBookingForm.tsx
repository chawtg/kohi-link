import { useEffect, useState, type FormEvent } from 'react'
import SuccessNotice from './ui/SuccessNotice'

type BookingItemFields = {
  sizePreset: string
  weightKg: string
}

type BookingSizePreset = {
  name: string
  maxLengthCm: number
  maxWidthCm: number
  maxHeightCm: number
}

type BookingOptions = {
  minItemWeightKg: number
  maxItemWeightKg: number
  sizePresets: BookingSizePreset[]
}

type BookingFields = {
  address: string
  accessNotes: string
  pickupDate: string
  slot: string
  contactNumber: string
}

type BookingErrors = Record<string, string[]>

type CustomerBookingFormProps = {
  apiBaseUrl: string
}

function isBookingSizePreset(value: unknown): value is BookingSizePreset {
  if (!value || typeof value !== 'object') return false
  const preset = value as Record<string, unknown>
  return typeof preset.name === 'string'
    && preset.name.length > 0
    && Number.isInteger(preset.maxLengthCm)
    && Number(preset.maxLengthCm) > 0
    && Number.isInteger(preset.maxWidthCm)
    && Number(preset.maxWidthCm) > 0
    && Number.isInteger(preset.maxHeightCm)
    && Number(preset.maxHeightCm) > 0
}

function isBookingOptions(value: unknown): value is BookingOptions {
  if (!value || typeof value !== 'object') return false
  const options = value as Record<string, unknown>
  return typeof options.minItemWeightKg === 'number'
    && Number.isFinite(options.minItemWeightKg)
    && options.minItemWeightKg > 0
    && typeof options.maxItemWeightKg === 'number'
    && Number.isFinite(options.maxItemWeightKg)
    && options.maxItemWeightKg >= options.minItemWeightKg
    && Array.isArray(options.sizePresets)
    && options.sizePresets.length > 0
    && options.sizePresets.every(isBookingSizePreset)
}

const emptyFields: BookingFields = {
  address: '',
  accessNotes: '',
  pickupDate: '',
  slot: '',
  contactNumber: '',
}

const maximumItems = 20

function formatPresetName(name: string) {
  return name.replace(/([a-z0-9])([A-Z])/g, '$1 $2')
}

function minimumPickupDate(now = new Date()) {
  const deadline = new Date(now.getTime() + 48 * 60 * 60 * 1000)
  const parts = new Intl.DateTimeFormat('en-NZ', {
    timeZone: 'Pacific/Auckland',
    year: 'numeric',
    month: '2-digit',
    day: '2-digit',
    hour: '2-digit',
    minute: '2-digit',
    second: '2-digit',
    hourCycle: 'h23',
  }).formatToParts(deadline)
  const values = Object.fromEntries(parts.map(({ type, value }) => [type, value]))
  const pickupDate = new Date(Date.UTC(
    Number(values.year),
    Number(values.month) - 1,
    Number(values.day),
  ))
  const deadlineTime = `${values.hour}:${values.minute}:${values.second}`
  if (deadlineTime > '09:00:00') pickupDate.setUTCDate(pickupDate.getUTCDate() + 1)

  return pickupDate.toISOString().slice(0, 10)
}

export default function CustomerBookingForm({ apiBaseUrl: apiBaseUrlProp }: CustomerBookingFormProps) {
  const [fields, setFields] = useState(emptyFields)
  const [items, setItems] = useState<BookingItemFields[]>([])
  const [errors, setErrors] = useState<BookingErrors>({})
  const [bookingOptions, setBookingOptions] = useState<BookingOptions | null>(null)
  const [bookingOptionsError, setBookingOptionsError] = useState('')
  const [formError, setFormError] = useState('')
  const [bookingReference, setBookingReference] = useState('')
  const [submitting, setSubmitting] = useState(false)
  const minDate = minimumPickupDate()

  useEffect(() => {
    let active = true
    fetch(`${apiBaseUrlProp}/api/bookings/config`, { credentials: 'include' })
      .then(async (response) => {
        if (!response.ok) throw new Error('Booking configuration request failed.')
        const options: unknown = await response.json()
        if (!isBookingOptions(options)) throw new Error('Booking configuration is invalid.')
        if (active) setBookingOptions(options)
      })
      .catch(() => {
        if (active) {
          setBookingOptionsError('Booking options could not be loaded. Refresh the page to try again.')
        }
      })
    return () => {
      active = false
    }
  }, [apiBaseUrlProp])

  function updateField(field: keyof BookingFields, value: string) {
    setFields((current) => ({ ...current, [field]: value }))
    setErrors((current) => {
      const remaining = { ...current }
      delete remaining[field]
      return remaining
    })
    setFormError('')
    setBookingReference('')
  }

  function updateItem(index: number, field: keyof BookingItemFields, value: string) {
    setItems((current) => current.map((item, itemIndex) =>
      itemIndex === index ? { ...item, [field]: value } : item))
    setErrors((current) => {
      const remaining = { ...current }
      delete remaining[`items[${index}]`]
      return remaining
    })
    setFormError('')
    setBookingReference('')
  }

  function addItem() {
    if (items.length >= maximumItems) return
    setItems((current) => [...current, { sizePreset: '', weightKg: '' }])
    setErrors((current) => {
      const remaining = { ...current }
      delete remaining.items
      return remaining
    })
    setBookingReference('')
  }

  function removeItem(index: number) {
    setItems((current) => current.filter((_, itemIndex) => itemIndex !== index))
    setErrors({})
    setBookingReference('')
  }

  function validate(options: BookingOptions): BookingErrors {
    const validationErrors: BookingErrors = {}
    if (!fields.address.trim()) validationErrors.address = ['Enter a pickup address.']
    if (!fields.contactNumber.trim()) validationErrors.contactNumber = ['Enter a contact number.']
    if (!fields.pickupDate) {
      validationErrors.pickupDate = ['Choose a pickup date.']
    } else if (fields.pickupDate < minDate) {
      validationErrors.pickupDate = ['Pickups must be booked at least 48 hours ahead']
    }
    if (!fields.slot) validationErrors.slot = ['Choose morning or afternoon']
    if (items.length < 1 || items.length > maximumItems) {
      validationErrors.items = ['A booking must include 1 to 20 items.']
    }

    items.forEach((item, index) => {
      const itemErrors: string[] = []
      const weight = Number(item.weightKg)
      if (!options.sizePresets.some((preset) => preset.name === item.sizePreset)) {
        itemErrors.push('Choose a valid size preset.')
      }
      if (!item.weightKg || !Number.isFinite(weight) || weight < options.minItemWeightKg) {
        itemErrors.push(
          `Enter an item weight from ${options.minItemWeightKg} to ${options.maxItemWeightKg} kg.`,
        )
      } else if (weight > options.maxItemWeightKg) {
        itemErrors.push(`Weight cannot be more than ${options.maxItemWeightKg} kg per item.`)
      }
      if (itemErrors.length > 0) validationErrors[`items[${index}]`] = itemErrors
    })
    return validationErrors
  }

  async function submitBooking(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    setErrors({})
    setFormError('')
    setBookingReference('')

    if (!bookingOptions) return

    const validationErrors = validate(bookingOptions)
    if (Object.keys(validationErrors).length > 0) {
      setErrors(validationErrors)
      return
    }

    setSubmitting(true)
    try {
      const response = await fetch(`${apiBaseUrlProp}/api/bookings`, {
        method: 'POST',
        credentials: 'include',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({
          ...fields,
          items: items.map((item) => ({
            sizePreset: item.sizePreset,
            weightKg: Number(item.weightKg),
          })),
        }),
      })

      if (!response.ok) {
        const problem = await response.json() as {
          errors?: BookingErrors
          detail?: string
          title?: string
        }
        if (problem.errors) {
          setErrors(problem.errors)
        } else {
          setFormError(problem.detail ?? problem.title ?? 'Booking could not be completed.')
        }
        return
      }

      const booking = await response.json() as { reference: string }
      setBookingReference(booking.reference)
      setFields(emptyFields)
      setItems([])
    } catch {
      setFormError('Could not connect to the booking service. Please try again.')
    } finally {
      setSubmitting(false)
    }
  }

  return (
    <section id="book-a-pickup" aria-labelledby="booking-heading">
      <h2 id="booking-heading">Book a pickup</h2>
      <p>
        Address lookup by <a href="https://openrouteservice.org/">openrouteservice</a>;
        map data © <a href="https://www.openstreetmap.org/copyright">OpenStreetMap contributors</a>.
      </p>
      <form aria-label="Book a pickup" noValidate onSubmit={submitBooking}>
        <label>
          Pickup address
          <input
            autoComplete="street-address"
            name="address"
            required
            value={fields.address}
            aria-invalid={Boolean(errors.address)}
            aria-describedby={errors.address ? 'booking-address-error' : undefined}
            onChange={(event) => updateField('address', event.target.value)}
          />
        </label>
        {errors.address && (
          <p className="field-error" id="booking-address-error">{errors.address[0]}</p>
        )}

        <label>
          Access notes (optional)
          <textarea
            name="accessNotes"
            value={fields.accessNotes}
            onChange={(event) => updateField('accessNotes', event.target.value)}
          />
        </label>

        <label>
          Pickup date
          <input
            name="pickupDate"
            min={minDate}
            required
            type="date"
            value={fields.pickupDate}
            aria-invalid={Boolean(errors.pickupDate)}
            aria-describedby={errors.pickupDate ? 'booking-date-error' : undefined}
            onChange={(event) => updateField('pickupDate', event.target.value)}
          />
        </label>
        {errors.pickupDate && (
          <p className="field-error" id="booking-date-error">{errors.pickupDate[0]}</p>
        )}

        <label>
          Pickup slot
          <select
            name="slot"
            required
            value={fields.slot}
            aria-invalid={Boolean(errors.slot)}
            aria-describedby={errors.slot ? 'booking-slot-error' : undefined}
            onChange={(event) => updateField('slot', event.target.value)}
          >
            <option value="">Choose morning or afternoon</option>
            <option value="Morning">Morning (09:00 to 13:00)</option>
            <option value="Afternoon">Afternoon (13:00 to 17:00)</option>
          </select>
        </label>
        {errors.slot && <p className="field-error" id="booking-slot-error">{errors.slot[0]}</p>}

        <label>
          Contact number
          <input
            autoComplete="tel"
            name="contactNumber"
            required
            type="tel"
            value={fields.contactNumber}
            aria-invalid={Boolean(errors.contactNumber)}
            aria-describedby={errors.contactNumber ? 'booking-phone-error' : undefined}
            onChange={(event) => updateField('contactNumber', event.target.value)}
          />
        </label>
        {errors.contactNumber && (
          <p className="field-error" id="booking-phone-error">{errors.contactNumber[0]}</p>
        )}

        <fieldset>
          <legend>Items to collect</legend>
          {errors.items && <p className="field-error">{errors.items[0]}</p>}
          {bookingOptionsError && <p className="form-error" role="alert">{bookingOptionsError}</p>}
          {!bookingOptions && !bookingOptionsError && (
            <p role="status">Loading booking options…</p>
          )}
          {items.map((item, index) => {
            const enteredWeight = Number(item.weightKg)
            const exceededWeightLimit = bookingOptions !== null
              && item.weightKg !== ''
              && Number.isFinite(enteredWeight)
              && enteredWeight > bookingOptions.maxItemWeightKg
            const itemError = exceededWeightLimit && bookingOptions
              ? `Weight cannot be more than ${bookingOptions.maxItemWeightKg} kg per item.`
              : errors[`items[${index}]`]?.[0]
            const weightHelpId = `booking-item-${index}-weight-help`
            const weightErrorId = `booking-item-${index}-weight-error`
            return (
              <fieldset key={index}>
                <legend>Item {index + 1}</legend>
                <label>
                  Size preset
                  <select
                    name={`items[${index}].sizePreset`}
                    required
                    value={item.sizePreset}
                    onChange={(event) => updateItem(index, 'sizePreset', event.target.value)}
                  >
                    <option value="">Choose a size</option>
                    {bookingOptions?.sizePresets.map((preset) => (
                      <option key={preset.name} value={preset.name}>
                        {formatPresetName(preset.name)} — {preset.maxLengthCm} × {preset.maxWidthCm} × {preset.maxHeightCm} cm
                      </option>
                    ))}
                  </select>
                </label>
                <label>
                  Weight (kg)
                  <input
                    aria-describedby={itemError
                      ? `${weightHelpId} ${weightErrorId}`
                      : weightHelpId}
                    aria-invalid={Boolean(itemError)}
                    name={`items[${index}].weightKg`}
                    min={bookingOptions?.minItemWeightKg}
                    max={bookingOptions?.maxItemWeightKg}
                    step="0.1"
                    required
                    type="number"
                    value={item.weightKg}
                    onChange={(event) => updateItem(index, 'weightKg', event.target.value)}
                  />
                </label>
                {bookingOptions && (
                  <p className="ui-form-field__helper" id={weightHelpId}>
                    Maximum {bookingOptions.maxItemWeightKg} kg per item
                  </p>
                )}
                {itemError && (
                  <p className="field-error" id={weightErrorId}>{itemError}</p>
                )}
                <button type="button" onClick={() => removeItem(index)}>Remove item</button>
              </fieldset>
            )
          })}
          <button type="button" disabled={items.length >= maximumItems} onClick={addItem}>
            Add item
          </button>
          {items.length >= maximumItems && (
            <p role="status">A booking must include 1 to 20 items.</p>
          )}
        </fieldset>

        {formError && <p className="form-error" role="alert">{formError}</p>}
        {bookingReference && (
          <SuccessNotice>
            Pickup requested. Booking reference: <strong>{bookingReference}</strong>
          </SuccessNotice>
        )}
        <button disabled={submitting || !bookingOptions} type="submit">
          {submitting ? 'Submitting booking…' : 'Book pickup'}
        </button>
      </form>
    </section>
  )
}
