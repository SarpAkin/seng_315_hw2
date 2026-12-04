import { NavLink } from 'react-router-dom'
import { useSession } from '../auth/SessionContext'
import { Button } from './Button'

const links = [
  { to: '/', label: 'Dashboard', end: true },
  { to: '/transfer', label: 'Transfer', end: false },
  { to: '/transactions', label: 'Transactions', end: false },
  { to: '/profile', label: 'Profile', end: false },
]

export function NavBar() {
  const { customer, logout } = useSession()

  return (
    <header className="topbar">
      <div className="topbar-inner">
        <NavLink to="/" className="brand" end>
          <span className="brand-mark" aria-hidden="true">
            B
          </span>
          <span>BankConnect</span>
        </NavLink>

        <nav className="nav-links" aria-label="Main navigation">
          {links.map((link) => (
            <NavLink
              key={link.to}
              to={link.to}
              end={link.end}
              className={({ isActive }) => `nav-link ${isActive ? 'active' : ''}`.trim()}
            >
              {link.label}
            </NavLink>
          ))}
        </nav>

        <div className="nav-account">
          {customer ? <span className="nav-customer">{customer.firstName} {customer.lastName}</span> : null}
          <Button variant="ghost" className="btn-small" onClick={logout}>
            Sign out
          </Button>
        </div>
      </div>
    </header>
  )
}
