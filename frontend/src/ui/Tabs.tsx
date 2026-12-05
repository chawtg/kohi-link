import { useRef, type KeyboardEvent, type ReactNode } from 'react'

export type TabItem<T extends string> = {
  id: T
  label: string
}

type TabsProps<T extends string> = {
  tabs: readonly TabItem<T>[]
  activeId: T
  onChange: (id: T) => void
  label: string
  idPrefix: string
  children: ReactNode
}

export default function Tabs<T extends string>({
  tabs,
  activeId,
  onChange,
  label,
  idPrefix,
  children,
}: TabsProps<T>) {
  const tabRefs = useRef<Array<HTMLButtonElement | null>>([])

  function moveFocus(event: KeyboardEvent<HTMLButtonElement>, index: number) {
    const lastIndex = tabs.length - 1
    let nextIndex: number | null = null
    if (event.key === 'ArrowRight') nextIndex = index === lastIndex ? 0 : index + 1
    if (event.key === 'ArrowLeft') nextIndex = index === 0 ? lastIndex : index - 1
    if (event.key === 'Home') nextIndex = 0
    if (event.key === 'End') nextIndex = lastIndex
    if (nextIndex === null) return

    event.preventDefault()
    onChange(tabs[nextIndex].id)
    tabRefs.current[nextIndex]?.focus()
  }

  return (
    <div className="ui-tabs">
      <div aria-label={label} className="ui-tabs__list" role="tablist">
        {tabs.map((tab, index) => (
          <button
            aria-controls={`${idPrefix}-panel-${tab.id}`}
            aria-selected={tab.id === activeId}
            className="ui-tabs__tab"
            id={`${idPrefix}-tab-${tab.id}`}
            key={tab.id}
            ref={(element) => {
              tabRefs.current[index] = element
            }}
            role="tab"
            tabIndex={tab.id === activeId ? 0 : -1}
            type="button"
            onClick={() => onChange(tab.id)}
            onKeyDown={(event) => moveFocus(event, index)}
          >
            {tab.label}
          </button>
        ))}
      </div>
      <div
        aria-labelledby={`${idPrefix}-tab-${activeId}`}
        className="ui-tabs__panel"
        id={`${idPrefix}-panel-${activeId}`}
        role="tabpanel"
      >
        {children}
      </div>
    </div>
  )
}
