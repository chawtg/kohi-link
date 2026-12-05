import { useCallback, useEffect, useState } from 'react'

function readTab<T extends string>(param: string, tabs: readonly T[], fallback: T): T {
  const value = new URLSearchParams(window.location.search).get(param)
  return tabs.find((tab) => tab === value) ?? fallback
}

// Keeps the selected tab in the query string so refresh, back and deep links work.
export default function useUrlTab<T extends string>(
  tabs: readonly T[],
  fallback: T,
  param = 'tab',
): [T, (tab: T) => void] {
  const [tab, setTab] = useState<T>(() => readTab(param, tabs, fallback))

  useEffect(() => {
    function syncTab() {
      setTab(readTab(param, tabs, fallback))
    }

    window.addEventListener('popstate', syncTab)
    return () => window.removeEventListener('popstate', syncTab)
  }, [fallback, param, tabs])

  const selectTab = useCallback((next: T) => {
    const url = new URL(window.location.href)
    url.searchParams.set(param, next)
    window.history.pushState(null, '', `${url.pathname}${url.search}${url.hash}`)
    setTab(next)
  }, [param])

  return [tab, selectTab]
}
