import { fireEvent, render, screen } from '@testing-library/react'
import { useState } from 'react'
import { afterEach, describe, expect, it } from 'vitest'
import ProgressBar from './ProgressBar'
import Tabs from './Tabs'
import useUrlTab from './useUrlTab'

const ids = ['one', 'two'] as const
const items = [
  { id: 'one', label: 'First' },
  { id: 'two', label: 'Second' },
] as const

function UrlTabs() {
  const [tab, selectTab] = useUrlTab(ids, 'one')
  return (
    <Tabs activeId={tab} idPrefix="t" label="Demo" tabs={items} onChange={selectTab}>
      <p>{tab} content</p>
    </Tabs>
  )
}

function StateTabs() {
  const [tab, setTab] = useState<'one' | 'two'>('one')
  return (
    <Tabs activeId={tab} idPrefix="s" label="Demo" tabs={items} onChange={setTab}>
      <p>{tab} content</p>
    </Tabs>
  )
}

afterEach(() => window.history.replaceState(null, '', '/'))

describe('Tabs', () => {
  it('marks the active tab and moves with the arrow keys', () => {
    render(<StateTabs />)
    const first = screen.getByRole('tab', { name: 'First' })
    expect(first).toHaveAttribute('aria-selected', 'true')
    fireEvent.keyDown(first, { key: 'ArrowRight' })
    expect(screen.getByRole('tab', { name: 'Second' })).toHaveAttribute('aria-selected', 'true')
    expect(screen.getByRole('tabpanel')).toHaveTextContent('two content')
  })

  it('keeps the selected tab in the URL and restores it', () => {
    window.history.replaceState(null, '', '/page?tab=two')
    render(<UrlTabs />)
    expect(screen.getByRole('tabpanel')).toHaveTextContent('two content')
    fireEvent.click(screen.getByRole('tab', { name: 'First' }))
    expect(window.location.search).toBe('?tab=one')
  })
})

describe('ProgressBar', () => {
  it('exposes its value and clamps an over-limit value', () => {
    render(<ProgressBar label="Weight used" max={10} tone="danger" value={12} />)
    const bar = screen.getByRole('progressbar', { name: 'Weight used' })
    expect(bar).toHaveAttribute('aria-valuenow', '10')
    expect(bar).toHaveAttribute('aria-valuemax', '10')
  })
})
