export type AppRole = 'Customer' | 'Coordinator' | 'Driver'

export type NavigationIcon =
  | 'bookings'
  | 'new-booking'
  | 'today'
  | 'requests'
  | 'routes'
  | 'fleet'

type NavigationItem = {
  label: string
  path: string
  icon: NavigationIcon
  allowedRoles: readonly AppRole[]
}

export const navItemsByRole: Record<AppRole, readonly NavigationItem[]> = {
  Customer: [
    { label: 'My bookings', path: '/bookings', icon: 'bookings', allowedRoles: ['Customer'] },
    { label: 'New booking', path: '/bookings/new', icon: 'new-booking', allowedRoles: ['Customer'] },
  ],
  Coordinator: [
    { label: 'Today', path: '/coordinator', icon: 'today', allowedRoles: ['Coordinator'] },
    { label: 'Requests', path: '/coordinator/requests', icon: 'requests', allowedRoles: ['Coordinator'] },
    { label: 'Routes', path: '/coordinator/routes', icon: 'routes', allowedRoles: ['Coordinator'] },
    { label: 'Fleet and shifts', path: '/coordinator/fleet', icon: 'fleet', allowedRoles: ['Coordinator'] },
  ],
  Driver: [
    { label: "Today's route", path: '/driver', icon: 'routes', allowedRoles: ['Driver'] },
  ],
}
