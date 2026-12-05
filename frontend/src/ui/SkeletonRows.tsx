type SkeletonRowsProps = {
  label: string
  rows?: number
}

// Placeholder lines while data loads. One status region announces the loading label;
// the bars themselves are hidden from assistive technology.
export default function SkeletonRows({ label, rows = 3 }: SkeletonRowsProps) {
  return (
    <div aria-label={label} className="ui-skeleton-rows" role="status">
      {Array.from({ length: rows }, (_, index) => (
        <span aria-hidden="true" className="ui-skeleton ui-skeleton--row" key={index} />
      ))}
    </div>
  )
}
