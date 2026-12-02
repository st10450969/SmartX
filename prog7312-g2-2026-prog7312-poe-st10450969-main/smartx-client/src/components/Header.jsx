import { Link, NavLink } from "react-router-dom";
import { useAuth } from "../AuthContext";

const linkClass = ({ isActive }) => "nav-link" + (isActive ? " active" : "");

export default function Header() {
  const { logout } = useAuth();

  return (
    <header className="app-header">
      <div className="app-header-inner">
        <Link to="/" className="app-logo">
          <span className="app-logo-mark">SX</span>
          <span>SmartX Gateway</span>
        </Link>

        <nav className="nav-links">
          <NavLink to="/" end className={linkClass}>Dashboard</NavLink>
          <NavLink to="/ingestion" className={linkClass}>Sensor Ingestion</NavLink>
          <NavLink to="/stream" className={linkClass}>Command Stream</NavLink>
          <NavLink to="/topology" className={linkClass}>Network Topology</NavLink>
        </nav>

        <button onClick={logout} className="btn btn-ghost">Log Out</button>
      </div>
    </header>
  );
}
