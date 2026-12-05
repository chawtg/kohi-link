import DriverManagement from './DriverManagement'
import DriverShiftManagement from './DriverShiftManagement'
import VehicleManagement from './VehicleManagement'
import Tabs, { type TabItem } from './ui/Tabs'
import useUrlTab from './ui/useUrlTab'

type CoordinatorFleetProps = {
  apiBaseUrl: string
}

const fleetTabIds = ['vehicles', 'drivers'] as const
type FleetTab = typeof fleetTabIds[number]
const fleetTabs: readonly TabItem<FleetTab>[] = [
  { id: 'vehicles', label: 'Vehicles' },
  { id: 'drivers', label: 'Drivers and shifts' },
]

export default function CoordinatorFleet({ apiBaseUrl }: CoordinatorFleetProps) {
  const [activeTab, selectTab] = useUrlTab(fleetTabIds, 'vehicles')

  return (
    <Tabs
      activeId={activeTab}
      idPrefix="fleet"
      label="Fleet"
      tabs={fleetTabs}
      onChange={selectTab}
    >
      {activeTab === 'vehicles' && <VehicleManagement apiBaseUrl={apiBaseUrl} />}
      {activeTab === 'drivers' && (
        <>
          <DriverManagement apiBaseUrl={apiBaseUrl} />
          <DriverShiftManagement apiBaseUrl={apiBaseUrl} />
        </>
      )}
    </Tabs>
  )
}
