type ToastProps = {
  message: string
  tone?: 'success' | 'error' | 'info'
  role?: 'status' | 'alert'
}

export default function Toast({ message, tone = 'info', role = 'status' }: ToastProps) {
  return (
    <div className={`ui-toast ui-toast--${tone}`} role={role}>
      {message}
    </div>
  )
}
