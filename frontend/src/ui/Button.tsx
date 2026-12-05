import type { ButtonHTMLAttributes, ReactNode } from 'react'

export type ButtonProps = ButtonHTMLAttributes<HTMLButtonElement> & {
  variant?: 'primary' | 'secondary' | 'danger' | 'ghost'
  loading?: boolean
  loadingLabel?: string
  iconOnlyLabel?: string
  children: ReactNode
}

export default function Button({
  variant = 'primary',
  loading = false,
  loadingLabel = 'Loading…',
  iconOnlyLabel,
  children,
  disabled,
  className,
  'aria-label': ariaLabel,
  ...props
}: ButtonProps) {
  return (
    <button
      {...props}
      aria-label={ariaLabel ?? iconOnlyLabel}
      aria-busy={loading || undefined}
      className={`ui-button ui-button--${variant}${className ? ` ${className}` : ''}`}
      disabled={disabled || loading}
    >
      {loading ? loadingLabel : children}
    </button>
  )
}
