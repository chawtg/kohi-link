import { useEffect, useRef, useState, type FormEvent, type KeyboardEvent } from 'react'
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

type AddressSuggestionsState = 'idle' | 'loading' | 'ready' | 'unavailable'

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
  const [addressSuggestions, setAddressSuggestions] = useState<string[]>([])
  const [suggestionsState, setSuggestionsState] = useState<AddressSuggestionsState>('idle')
  const [addressFocused, setAddressFocused] = useState(false)
  const [addressRetry, setAddressRetry] = useState(0)
  const [verifiedAddress, setVerifiedAddress] = useState('')
  const [addressChecking, setAddressChecking] = useState(false)
  const [activeSuggestionIndex, setActiveSuggestionIndex] = useState(-1)
  const addressValidationSequence = useRef(0)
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

  useEffect(() => {
    const query = fields.address.trim()
    if (!addressFocused || query.length < 3 || verifiedAddress === query) return

    const controller = new AbortController()
    let active = true
    const timer = window.setTimeout(async () => {
      setSuggestionsState('loading')
      try {
        const response = await fetch(`${apiBaseUrlProp}/api/bookings/address-suggestions`, {
          method: 'POST',
          credentials: 'include',
          headers: { 'Content-Type': 'application/json' },
          body: JSON.stringify({ query }),
          signal: controller.signal,
        })
        if (!response.ok) throw new Error('Address suggestions are unavailable.')
        const result = await response.json() as { suggestions?: unknown }
        if (!Array.isArray(result.suggestions)
          || !result.suggestions.every((suggestion) => typeof suggestion === 'string')) {
          throw new Error('Address suggestions are unavailable.')
        }
        if (!active) return
        setAddressSuggestions(result.suggestions.filter((suggestion) => suggestion.trim().length > 0))
        setSuggestionsState('ready')
      } catch {
        if (!active || controller.signal.aborted) return
        setAddressSuggestions([])
        setSuggestionsState('unavailable')
      }
    }, 250)

    return () => {
      active = false
      window.clearTimeout(timer)
      controller.abort()
    }
  }, [addressFocused, addressRetry, apiBaseUrlProp, fields.address, verifiedAddress])

  function updateField(field: keyof BookingFields, value: string) {
    setFields((current) => ({ ...current, [field]: value }))
    setErrors((current) => {
      const remaining = { ...current }
      delete remaining[field]
      return remaining
    })
    if (field === 'address') {
      addressValidationSequence.current += 1
      setVerifiedAddress('')
      setAddressSuggestions([])
      setSuggestionsState('idle')
      setAddressChecking(false)
      setActiveSuggestionIndex(-1)
    }
    setFormError('')
    setBookingReference('')
  }

  async function checkAddress(address: string): Promise<boolean> {
    const normalizedAddress = address.trim()
    if (!normalizedAddress) return false
    if (verifiedAddress === normalizedAddress) return true

    const sequence = ++addressValidationSequence.current
    setAddressFocused(false)
    setAddressSuggestions([])
    setSuggestionsState('idle')
    setActiveSuggestionIndex(-1)
    setAddressChecking(true)
    setErrors((current) => {
      const remaining = { ...current }
      delete remaining.address
      return remaining
    })

    try {
      const response = await fetch(`${apiBaseUrlProp}/api/bookings/address-validation`, {
        method: 'POST',
        credentials: 'include',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({ address: normalizedAddress }),
      })
      if (!response.ok) throw new Error('Address lookup is unavailable.')
      const result = await response.json() as { status?: unknown }
      if (sequence !== addressValidationSequence.current) return false

      if (result.status === 'found') {
        setVerifiedAddress(normalizedAddress)
        return true
      }
      if (result.status === 'outsideServiceArea') {
        setErrors((current) => ({ ...current, address: ['We currently only collect within Auckland.'] }))
        return false
      }
      if (result.status === 'notFound') {
        setErrors((current) => ({
          ...current,
          address: ["We couldn't find that address. Check it or choose a suggestion."],
        }))
        return false
      }
      throw new Error('Address lookup returned an unexpected result.')
    } catch {
      if (sequence === addressValidationSequence.current) {
        setErrors((current) => ({
          ...current,
          address: ['Address lookup is unavailable. Retry the address check before booking.'],
        }))
      }
      return false
    } finally {
      if (sequence === addressValidationSequence.current) setAddressChecking(false)
    }
  }

  function selectAddressSuggestion(suggestion: string) {
    updateField('address', suggestion)
    setVerifiedAddress(suggestion.trim())
    setAddressSuggestions([])
    setSuggestionsState('idle')
    setAddressFocused(false)
  }

  function handleAddressKeyDown(event: KeyboardEvent<HTMLInputElement>) {
    if (event.key === 'ArrowDown' && addressSuggestions.length > 0) {
      event.preventDefault()
      setActiveSuggestionIndex((current) => (current + 1) % addressSuggestions.length)
    } else if (event.key === 'ArrowUp' && addressSuggestions.length > 0) {
      event.preventDefault()
      setActiveSuggestionIndex((current) =>
        current <= 0 ? addressSuggestions.length - 1 : current - 1)
    } else if (event.key === 'Enter' && activeSuggestionIndex >= 0) {
      event.preventDefault()
      selectAddressSuggestion(addressSuggestions[activeSuggestionIndex])
    } else if (event.key === 'Escape') {
      setAddressSuggestions([])
      setSuggestionsState('idle')
      setActiveSuggestionIndex(-1)
    }
  }

  function handleAddressBlur() {
    setAddressFocused(false)
    setAddressSuggestions([])
    setSuggestionsState('idle')
    setActiveSuggestionIndex(-1)
    if (fields.address.trim() && verifiedAddress !== fields.address.trim()) {
      void checkAddress(fields.address)
    }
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
      if (verifiedAddress !== fields.address.trim() && !await checkAddress(fields.address)) {
        return
      }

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
      setVerifiedAddress('')
      setAddressSuggestions([])
      setSuggestionsState('idle')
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
            aria-activedescendant={activeSuggestionIndex >= 0
              ? `pickup-address-option-${activeSuggestionIndex}`
              : undefined}
            aria-autocomplete="list"
            aria-controls={addressSuggestions.length > 0 ? 'pickup-address-suggestions' : undefined}
            aria-expanded={addressFocused && addressSuggestions.length > 0}
            name="address"
            maxLength={500}
            required
            value={fields.address}
            aria-invalid={Boolean(errors.address)}
            aria-describedby={errors.address
              ? 'booking-address-error'
              : suggestionsState === 'unavailable'
                ? 'booking-address-lookup-status'
                : undefined}
            onBlur={handleAddressBlur}
            onChange={(event) => updateField('address', event.target.value)}
            onFocus={() => setAddressFocused(true)}
            onKeyDown={handleAddressKeyDown}
          />
        </label>
        {suggestionsState === 'loading' && (
          <p role="status">Looking up Auckland addresses…</p>
        )}
        {suggestionsState === 'unavailable' && (
          <p className="form-error" id="booking-address-lookup-status" role="alert">
            Address suggestions are unavailable.{' '}
            <button
              onMouseDown={(event) => event.preventDefault()}
              onClick={() => setAddressRetry((retry) => retry + 1)}
              type="button"
            >
              Retry suggestions
            </button>
          </p>
        )}
        {addressFocused && suggestionsState === 'ready' && addressSuggestions.length === 0 && (
          <p role="status">No Auckland address suggestions found. Check the address or keep typing.</p>
        )}
        {addressFocused && addressSuggestions.length > 0 && (
          <ul
            aria-label="Pickup address suggestions"
            className="address-suggestions"
            id="pickup-address-suggestions"
            role="listbox"
          >
            {addressSuggestions.map((suggestion, index) => (
              <li key={`${suggestion}-${index}`} role="presentation">
                <button
                  aria-selected={activeSuggestionIndex === index}
                  className="address-suggestions__option"
                  id={`pickup-address-option-${index}`}
                  onMouseDown={(event) => event.preventDefault()}
                  onClick={() => selectAddressSuggestion(suggestion)}
                  role="option"
                  type="button"
                >
                  {suggestion}
                </button>
              </li>
            ))}
          </ul>
        )}
        {errors.address && (
          <p className="field-error" id="booking-address-error">{errors.address[0]}</p>
        )}
        {addressChecking && <p role="status">Checking pickup address…</p>}
        {errors.address?.[0].startsWith('Address lookup is unavailable') && (
          <button
            onClick={() => void checkAddress(fields.address)}
            type="button"
          >
            Retry address check
          </button>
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
          {addressChecking ? 'Checking address…' : submitting ? 'Submitting booking…' : 'Book pickup'}
        </button>
      </form>
    </section>
  )
}
