import { cloneElement, isValidElement, type ReactElement, type ReactNode } from 'react'

type FormFieldProps = {
  id: string
  label: string
  helper?: string
  error?: string
  required?: boolean
  children: ReactNode
}

export default function FormField({ id, label, helper, error, required, children }: FormFieldProps) {
  const helperId = helper ? `${id}-helper` : undefined
  const errorId = error ? `${id}-error` : undefined
  const describedBy = [helperId, errorId].filter(Boolean).join(' ') || undefined
  const child = isValidElement(children)
    ? cloneElement(children as ReactElement<{
        'aria-describedby'?: string
        'aria-invalid'?: boolean
      }>, {
        'aria-describedby': describedBy,
        'aria-invalid': error ? true : undefined,
      })
    : children
  return (
    <div className="ui-form-field">
      <label htmlFor={id}>
        {label}
        {required && <span aria-hidden="true"> *</span>}
      </label>
      {helper && <p className="ui-form-field__helper" id={helperId}>{helper}</p>}
      {child}
      {error && (
        <p className="ui-form-field__error" id={errorId} role="alert">
          {error}
        </p>
      )}
    </div>
  )
}
