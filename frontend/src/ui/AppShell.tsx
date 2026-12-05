import { useState, type ReactNode } from 'react'
import SkipLink from './SkipLink'
import { navItemsByRole, type AppRole, type NavigationIcon } from './navigation'
import PageHeader from './PageHeader'
import Avatar from './Avatar'

export type { AppRole } from './navigation'

type AppShellProps = {
  role: AppRole
  accountName?: string
  activePath: string
  homePath: string
  pageTitle: string
  showAccountPage?: boolean
  signingOut: boolean
  onNavigate: (path: string) => void
  onSignOut: () => void
  children: ReactNode
}

function NavigationIconView({ name }: { name: NavigationIcon }) {
  const icon = {
    bookings: (
      <>
        <rect x="4" y="4" width="16" height="17" rx="2" />
        <path d="M8 2v4M16 2v4M4 9h16M8 13h3M8 17h6" />
      </>
    ),
    'new-booking': (
      <>
        <circle cx="12" cy="12" r="9" />
        <path d="M12 8v8M8 12h8" />
      </>
    ),
    today: (
      <>
        <rect x="4" y="5" width="16" height="16" rx="2" />
        <path d="M8 3v4M16 3v4M4 10h16M8 14h3" />
      </>
    ),
    requests: (
      <>
        <path d="M5 4h14v16H5zM8 8h8M8 12h8M8 16h5" />
      </>
    ),
    routes: (
      <>
        <circle cx="6" cy="18" r="2" />
        <circle cx="18" cy="6" r="2" />
        <path d="M8 18c6 0 2-10 8-10" />
      </>
    ),
    fleet: (
      <>
        <path d="M3 7h12v10H3zM15 10h4l2 3v4h-6z" />
        <circle cx="7" cy="18" r="2" />
        <circle cx="18" cy="18" r="2" />
      </>
    ),
    account: (
      <>
        <circle cx="12" cy="8" r="3" />
        <path d="M5 20a7 7 0 0 1 14 0" />
      </>
    ),
  }[name]

  return (
    <svg
      aria-hidden="true"
      className="app-shell__nav-icon"
      fill="none"
      stroke="currentColor"
      strokeLinecap="round"
      strokeLinejoin="round"
      strokeWidth="1.8"
      viewBox="0 0 24 24"
    >
      {icon}
    </svg>
  )
}

function RoleNavigation({
  role,
  activePath,
  onNavigate,
  id,
}: {
  role: AppRole
  activePath: string
  onNavigate: (path: string) => void
  id?: string
}) {
  const items = navItemsByRole[role].filter((item) => item.allowedRoles.includes(role))

  return (
    <nav
      aria-label="Primary"
      className={`app-shell__nav app-shell__nav--${role.toLowerCase()}`}
      id={id}
    >
      {items.map((item, index) => (
        <a
          aria-current={activePath === item.path ? 'page' : undefined}
          className={index === 1 && role === 'Customer'
            ? 'app-shell__nav-link app-shell__nav-link--primary'
            : 'app-shell__nav-link'}
          href={item.path}
          key={item.path}
          onClick={(event) => {
            if (
              event.button !== 0
              || event.metaKey
              || event.ctrlKey
              || event.shiftKey
              || event.altKey
            ) return
            event.preventDefault()
            onNavigate(item.path)
          }}
        >
          <NavigationIconView name={item.icon} />
          <span>{item.label}</span>
        </a>
      ))}
    </nav>
  )
}

export default function AppShell({
  role,
  accountName,
  activePath,
  homePath,
  pageTitle,
  showAccountPage = false,
  signingOut,
  onNavigate,
  onSignOut,
  children,
}: AppShellProps) {
  const [coordinatorMenuOpen, setCoordinatorMenuOpen] = useState(false)

  function navigate(path: string) {
    onNavigate(path)
    setCoordinatorMenuOpen(false)
  }

  return (
    <>
      <SkipLink />
      <div className={`app-shell app-shell--${role.toLowerCase()}`}>
        <header className="app-shell__header">
          <a
            aria-label="KohiLink home"
            className="app-shell__brand"
            href={homePath}
            onClick={(event) => {
              if (
                event.button !== 0
                || event.metaKey
                || event.ctrlKey
                || event.shiftKey
                || event.altKey
              ) return
              event.preventDefault()
              navigate(homePath)
            }}
          >
            KohiLink
          </a>
          <span className="app-shell__role">{role}</span>
          <details className="app-shell__account-menu">
            <summary>
              <Avatar name={accountName || role} size="small" />
              <span className="app-shell__account-menu-text">
                <strong>{accountName || role}</strong>
                <span>{role}</span>
              </span>
            </summary>
            <div className="app-shell__account-menu-panel">
              <span>{accountName || role}</span>
              <span>{role}</span>
              <button
                aria-label="Sign out from account menu"
                disabled={signingOut}
                type="button"
                onClick={onSignOut}
              >
                {signingOut ? 'Signing out…' : 'Sign out'}
              </button>
            </div>
          </details>
          {role === 'Coordinator' && (
            <button
              aria-controls="coordinator-navigation"
              aria-expanded={coordinatorMenuOpen}
              className="app-shell__menu-toggle"
              type="button"
              onClick={() => setCoordinatorMenuOpen((open) => !open)}
            >
              {coordinatorMenuOpen ? 'Close menu' : 'Menu'}
            </button>
          )}
          {role !== 'Coordinator' && (
            <RoleNavigation
              role={role}
              activePath={activePath}
              onNavigate={navigate}
            />
          )}
        </header>

        {role === 'Coordinator' && (
          <aside
            className="app-shell__sidebar"
            data-open={coordinatorMenuOpen}
          >
            <RoleNavigation
              id="coordinator-navigation"
              role={role}
              activePath={activePath}
              onNavigate={navigate}
            />
          </aside>
        )}

        <main className="app-shell__main" id="main-content">
          <PageHeader title={pageTitle} />
          {children}
          {showAccountPage && (
            <section aria-label="Account" className="app-shell__account">
              <div>
                <h2>Account</h2>
                <p>Signed in as a {role.toLowerCase()}.</p>
              </div>
              <button disabled={signingOut} type="button" onClick={onSignOut}>
                {signingOut ? 'Signing out…' : 'Sign out'}
              </button>
            </section>
          )}
        </main>
      </div>
    </>
  )
}
