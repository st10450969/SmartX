import { useEffect, useState } from "react";
import Layout from "../components/Layout";
import NarrationFeed from "../components/NarrationFeed";
import ZoneTreeView from "../components/ZoneTreeView";
import { getSensors, getZones, registerSensorWithFile, getAttachmentUrl, logReading } from "../api";
import {
  ALLOWED_EXTENSIONS,
  CATEGORIES,
  DOCUMENT_TYPES,
  UNIT_FOR_CATEGORY,
  formatMac,
  formatSize,
  validateFile,
  validateRegistration,
} from "../Validation";
import "../Ingestion.css";

// Shows how much the latest reading moved from the one before it.
function ChangeCell({ result }) {
  if (!result || !result.delta) return <span className="doc-none">—</span>;

  if (result.increased) return <span className="change-up">▲ {result.delta}</span>;
  if (result.delta.startsWith("-")) return <span className="change-down">▼ {result.delta}</span>;
  return <span className="change-flat">● {result.delta}</span>;
}

export default function SensorIngestion() {
  const [sensors, setSensors] = useState([]);
  const [zones, setZones] = useState(null);
  const [loadError, setLoadError] = useState("");

  const [mac, setMac] = useState("");
  const [location, setLocation] = useState("");
  const [category, setCategory] = useState(CATEGORIES[0]);
  const [docType, setDocType] = useState("Other");
  const [file, setFile] = useState(null);
  const [fileKey, setFileKey] = useState(0);
  const [errors, setErrors] = useState({});
  const [notice, setNotice] = useState("");
  const [submitting, setSubmitting] = useState(false);

  const [readingInputs, setReadingInputs] = useState({});
  const [readingErrors, setReadingErrors] = useState({});
  const [results, setResults] = useState({});

  useEffect(() => {
    refresh();
  }, []);

  function refresh() {
    getSensors()
      .then((list) => {
        setSensors(Array.isArray(list) ? list : []);
        setLoadError("");
      })
      .catch(() => setLoadError("Could not reach the API. Is SmartX.Api running?"));
    getZones()
      .then(setZones)
      .catch(() => {});
  }

  async function handleSubmit(e) {
    e.preventDefault();

    const found = validateRegistration({ mac, location });
    const fileError = validateFile(file);
    if (fileError) found.file = fileError;

    setErrors(found);
    setNotice("");
    if (Object.keys(found).length > 0) return;

    setSubmitting(true);
    try {
      const result = await registerSensorWithFile({ macAddress: mac, location, category, docType, file });
      if (result.error) {
        // Nothing was stored, so the form keeps what was typed and the user can correct it.
        setErrors({ form: `Not registered: ${result.error}` });
        return;
      }

      setNotice(
        file
          ? `Registered ${result.macAddress} with a ${docType.toLowerCase()} file attached (stored encrypted).`
          : `Registered ${result.macAddress}.`
      );
      setMac("");
      setLocation("");
      setDocType("Other");
      setFile(null);
      setFileKey((key) => key + 1);
      refresh();
    } catch {
      setErrors({ form: "Could not reach the API. Is SmartX.Api running?" });
    } finally {
      setSubmitting(false);
    }
  }

  async function handleLogReading(sensor) {
    const value = readingInputs[sensor.macAddress];
    if (value === undefined || value === "") return;

    try {
      const unit = UNIT_FOR_CATEGORY[sensor.category] ?? "units";
      const result = await logReading(sensor.macAddress, value, unit);

      if (result.error) {
        setReadingErrors((prev) => ({ ...prev, [sensor.macAddress]: result.error }));
        return;
      }
      setReadingErrors((prev) => ({ ...prev, [sensor.macAddress]: "" }));
      setResults((prev) => ({ ...prev, [sensor.macAddress]: result }));
      setReadingInputs((prev) => ({ ...prev, [sensor.macAddress]: "" }));
    } catch {
      setReadingErrors((prev) => ({ ...prev, [sensor.macAddress]: "Could not reach the API." }));
    }
  }

  return (
    <Layout>
      <h1 className="page-title">Sensor Data Ingestion</h1>
      <p className="page-subtitle">Register nodes, log readings, and read what the gateway noticed.</p>

      {loadError && <p className="error-text">{loadError}</p>}

      <NarrationFeed />

      <div className="card">
        <h2 className="card-title">Register a Sensor</h2>
        <form onSubmit={handleSubmit} noValidate>
          <div className="form-grid">
            <div className="field">
              <label htmlFor="mac">MAC address</label>
              <input
                id="mac"
                placeholder="00:1A:2B:3C:4D:5E"
                value={mac}
                onChange={(e) => setMac(formatMac(e.target.value))}
                aria-invalid={!!errors.mac}
                autoComplete="off"
              />
              {errors.mac && <span className="field-error">{errors.mac}</span>}
            </div>

            <div className="field">
              <label htmlFor="location">Location</label>
              <input
                id="location"
                placeholder="Facility A/Zone 1/Sub-Zone B"
                value={location}
                onChange={(e) => setLocation(e.target.value)}
                aria-invalid={!!errors.location}
              />
              {errors.location && <span className="field-error">{errors.location}</span>}
            </div>

            <div className="field">
              <label htmlFor="category">Category</label>
              <select id="category" value={category} onChange={(e) => setCategory(e.target.value)}>
                {CATEGORIES.map((c) => (
                  <option key={c} value={c}>{c}</option>
                ))}
              </select>
            </div>

            <div className="field">
              <label htmlFor="docType">Document type</label>
              <select id="docType" value={docType} onChange={(e) => setDocType(e.target.value)}>
                {DOCUMENT_TYPES.map((t) => (
                  <option key={t} value={t}>{t}</option>
                ))}
              </select>
            </div>

            <div className="field">
              <label htmlFor="file">Attach a file (optional, up to 5 MB)</label>
              <input
                id="file"
                key={fileKey}
                type="file"
                accept={ALLOWED_EXTENSIONS.join(",")}
                onChange={(e) => setFile(e.target.files[0] ?? null)}
                aria-invalid={!!errors.file}
              />
              {errors.file && <span className="field-error">{errors.file}</span>}
            </div>
          </div>

          <div className="form-actions">
            <button type="submit" className="btn btn-primary" disabled={submitting}>
              {submitting ? "Registering…" : "Register Sensor"}
            </button>
            {errors.form && <span className="error-text">{errors.form}</span>}
          </div>
        </form>
      </div>

      {notice && <p className="info-text">{notice}</p>}

      <div className="card">
        <h2 className="card-title">Registered Sensors ({sensors.length})</h2>
        {sensors.length === 0 ? (
          <p className="empty-state">No sensors registered yet.</p>
        ) : (
          <div className="table-scroll">
            <table className="sensor-table">
              <thead>
                <tr>
                  <th>MAC Address</th>
                  <th>Location</th>
                  <th>Category</th>
                  <th>Document</th>
                  <th>Log Reading</th>
                  <th>Change</th>
                  <th>Total</th>
                </tr>
              </thead>
              <tbody>
                {sensors.map((s) => (
                  <tr key={s.macAddress}>
                    <td>{s.macAddress}</td>
                    <td>{s.location}</td>
                    <td><span className="tag">{s.category}</span></td>
                    <td>
                      {s.attachmentPath ? (
                        <div>
                          <a className="doc-link" href={getAttachmentUrl(s.macAddress)} target="_blank" rel="noreferrer">
                            {s.attachmentName || "View Document"}
                          </a>
                          <div className="doc-meta">
                            <span className="tag">{s.attachmentType}</span>
                            <span>{formatSize(s.attachmentSize)}</span>
                          </div>
                        </div>
                      ) : (
                        <span className="doc-none">—</span>
                      )}
                    </td>
                    <td>
                      <div className="reading-cell">
                        <input
                          type="number"
                          step="any"
                          placeholder={UNIT_FOR_CATEGORY[s.category] ?? "value"}
                          aria-label={`Reading for ${s.macAddress}`}
                          value={readingInputs[s.macAddress] ?? ""}
                          onChange={(e) =>
                            setReadingInputs((prev) => ({ ...prev, [s.macAddress]: e.target.value }))
                          }
                        />
                        <button className="btn btn-ghost btn-small" onClick={() => handleLogReading(s)}>
                          Log
                        </button>
                      </div>
                      {readingErrors[s.macAddress] && (
                        <span className="field-error">{readingErrors[s.macAddress]}</span>
                      )}
                    </td>
                    <td><ChangeCell result={results[s.macAddress]} /></td>
                    <td>{results[s.macAddress]?.total ?? "—"}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        )}
      </div>

      <div className="card">
        <h2 className="card-title">Deployment Zones</h2>
        <ZoneTreeView zones={zones} />
      </div>
    </Layout>
  );
}