import RegistrationForm from './RegistrationForm'

const areas = [
  { name: 'Customer', description: 'Book, track, cancel and reschedule pickups' },
  { name: 'Coordinator', description: 'Review requests, manage the fleet, plan and approve routes' },
  { name: 'Driver', description: 'See today\u2019s route, update stops and capture proof of pickup' },
]

export default function App() {
  return (
    <main>
      <h1>KohiLink</h1>
      <p>Pickup booking and route planning for Auckland.</p>
      <ul>
        {areas.map((area) => (
          <li key={area.name}>
            <strong>{area.name}</strong>: {area.description}
          </li>
        ))}
      </ul>
      <RegistrationForm />
    </main>
  )
}
