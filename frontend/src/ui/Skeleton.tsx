type SkeletonProps = {
  width?: string
  height?: string
  label?: string
}

export default function Skeleton({
  width = '100%',
  height = '1rem',
  label = 'Loading',
}: SkeletonProps) {
  return (
    <span
      aria-label={label}
      className="ui-skeleton"
      role="status"
      style={{ width, height }}
    />
  )
}
