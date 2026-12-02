import { Link } from "react-router-dom";
import Layout from "../components/Layout";

export default function LandingMenu() {
  return (
    <Layout>
      <h1 className="page-title">Dashboard</h1>
      <p className="page-subtitle">Select a module to manage the Smart-X mesh network.</p>

      <div className="pillars">
        <Link to="/ingestion" className="pillar">
          <div className="pillar-title">Sensor Data Ingestion &amp; Telemetry</div>
          <div className="pillar-desc">Register sensors, attach logs, read what the gateway noticed.</div>
        </Link>

        <Link to="/stream" className="pillar">
          <div className="pillar-title">Real-Time Command Stream &amp; History</div>
          <div className="pillar-desc">Live device states, manual overrides with undo, suggested actions.</div>
        </Link>

        <Link to="/topology" className="pillar">
          <div className="pillar-title">Network Topology &amp; Mesh Routing</div>
          <div className="pillar-desc">See the mesh, trace routes, simulate failures, and search a sensor&apos;s history by time.</div>
        </Link>
      </div>
    </Layout>
  );
}
