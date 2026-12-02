export default function TelemetryPulse({ sensorCount }) {
  const isBusy = sensorCount >= 5;

  return (
    <div className="pulse-container">
      <div className={`pulse-dot ${isBusy ? "pulse-fast" : "pulse-slow"}`} />
      <span className="pulse-label">
        {sensorCount} nodes online · {isBusy ? "High activity" : "Nominal"}
      </span>
    </div>
  );
}