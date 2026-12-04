import { Outlet } from 'react-router-dom'
import { NavBar } from './NavBar'

export function Layout() {
  return (
    <div className="app-shell">
      <NavBar />
      <main className="container">
        <Outlet />
      </main>
      <footer className="app-footer">BankConnect demo · SOAP 1.1</footer>
    </div>
  )
}
