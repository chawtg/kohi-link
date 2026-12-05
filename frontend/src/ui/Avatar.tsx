type AvatarProps = {
  name: string
  size?: 'small' | 'medium'
}

export default function Avatar({ name, size = 'medium' }: AvatarProps) {
  const initials = name
    .trim()
    .split(/\s+/)
    .slice(0, 2)
    .map((part) => part[0]?.toUpperCase())
    .join('')

  return (
    <span aria-label={name} className={`ui-avatar ui-avatar--${size}`} role="img">
      {initials || '?'}
    </span>
  )
}
