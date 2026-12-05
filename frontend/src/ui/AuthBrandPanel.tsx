import { Package, Route as RouteIcon, Truck, type LucideIcon } from 'lucide-react'
import { HarbourContours, RouteLineVan } from './AuthIllustrations'
import BrandMark from './BrandMark'

type Area = {
  name: string
  description: string
}

type AuthBrandPanelProps = {
  areas: readonly Area[]
}

const roleIcons: Record<string, LucideIcon> = {
  Customer: Package,
  Coordinator: RouteIcon,
  Driver: Truck,
}

export default function AuthBrandPanel({ areas }: AuthBrandPanelProps) {
  return (
    <aside aria-label="About KohiLink" className="auth-brand-panel">
      <HarbourContours />
      <div className="auth-brand-panel__lockup">
        <BrandMark />
        <h1>KohiLink</h1>
      </div>
      <div className="auth-brand-panel__copy">
        <p className="auth-brand-panel__headline">
          Pickups across Auckland, planned and tracked.
        </p>
        <p className="auth-brand-panel__promise">
          Pickup booking and route planning for Auckland.
        </p>
      </div>
      <ul aria-label="Role areas" className="auth-roles">
        {areas.map((area) => {
          const Icon = roleIcons[area.name] ?? Package
          return (
            <li key={area.name}>
              <span aria-hidden="true" className="auth-roles__icon">
                <Icon size={20} />
              </span>
              <span className="auth-roles__text">
                <strong>{area.name}</strong>
                <span>{area.description}</span>
              </span>
            </li>
          )
        })}
      </ul>
      <RouteLineVan className="auth-brand-panel__route" />
    </aside>
  )
}
