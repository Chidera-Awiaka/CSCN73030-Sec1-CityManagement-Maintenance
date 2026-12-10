import { useState } from "react";
import { API_BASE, call, formatDate } from "./api";

type Person = {
  staffNumber: string;
  displayName: string;
  currentRole: string | null;
  currentService: string | null;
};
type Directory = { items: Person[]; page: number; pageSize: number; total: number };
type Eligibility = {
  eligible: boolean;
  at: string;
  reasons: { message: string }[];
  warnings: { message: string }[];
};
type Shift = {
  rosterEntryId: number;
  staffNumber: string;
  staffName: string;
  serviceName: string;
  shiftStart: string;
  shiftEnd: string;
  status: string;
};

function StaffRow({ person }: { person: Person }) {
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState("");
  const [result, setResult] = useState<Eligibility | null>(null);
  const path = `/staff/hr/${encodeURIComponent(person.staffNumber)}`;

  async function check() {
    setBusy(true);
    setError("");
    setResult(null);
    const response = await call<Eligibility>("GET", path + "/eligibility");
    if (response.ok && typeof response.data?.eligible === "boolean") setResult(response.data);
    else setError(response.error ?? "Duty eligibility is unavailable.");
    setBusy(false);
  }

  return (
    <article className="card">
      <div className="card-top">
        <div>
          <strong>{person.displayName}</strong> · {person.staffNumber}
          <p>{[person.currentRole, person.currentService].filter(Boolean).join(" · ") || "No current role listed"}</p>
          <a href={API_BASE + path} target="_blank" rel="noreferrer">View HR profile (JSON)</a>
        </div>
        <button type="button" disabled={busy} onClick={check} aria-label={`Check duty eligibility for ${person.displayName}`}>
          {busy ? "Checking…" : "Check duty eligibility"}
        </button>
      </div>
      {error && <p role="alert" className="alert alert-error">{error}</p>}
      {result && (
        <div className="card-text" role="status">
          <span className={`badge ${result.eligible ? "badge-accepted" : "badge-rejected"}`}>
            {result.eligible ? "Eligible for duty" : "Ineligible for duty"}
          </span>{" "}
          <small>Checked across services at {formatDate(result.at)}</small>
          {result.reasons.map((issue, i) => <p key={i}>{issue.message}</p>)}
          {result.warnings.map((issue, i) => <p key={i}>Advisory — {issue.message}</p>)}
        </div>
      )}
    </article>
  );
}

export default function StaffHrPanel() {
  const [query, setQuery] = useState("");
  const [department, setDepartment] = useState("");
  const [filters, setFilters] = useState({ q: "", department: "" });
  const [directory, setDirectory] = useState<Directory | null>(null);
  const [shifts, setShifts] = useState<Shift[] | null>(null);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState("");

  async function search(page: number, values = filters) {
    setBusy(true);
    setError("");
    setShifts(null);
    setDirectory(null);
    setFilters(values);
    const params = new URLSearchParams({ page: String(page), pageSize: "10" });
    if (values.q) params.set("q", values.q);
    if (values.department) params.set("department", values.department);
    const response = await call<Directory>("GET", `/staff/hr?${params}`);
    if (response.ok && response.data && Array.isArray(response.data.items)) setDirectory(response.data);
    else setError(response.error ?? "Staff/HR returned an unexpected directory response.");
    setBusy(false);
  }

  async function showRoster() {
    setBusy(true);
    setError("");
    setDirectory(null);
    setShifts(null);
    const response = await call<Shift[]>("GET", "/staff/hr/rosters");
    if (response.ok && Array.isArray(response.data)) setShifts(response.data);
    else setError(response.error ?? "The Staff/HR roster is unavailable.");
    setBusy(false);
  }

  return (
    <section className="card" aria-label="Staff/HR">
      <div className="panel-header">
        <h3>Staff/HR directory</h3>
        <p>Search live staff records or leave both fields blank to list everyone. Assign employees from the Interventions page.</p>
      </div>
      <form className="toolbar" onSubmit={event => {
        event.preventDefault();
        void search(1, { q: query.trim(), department: department.trim() });
      }}>
        <label className="field grow">Name or staff number
          <input type="search" value={query} onChange={event => setQuery(event.target.value)} />
        </label>
        <label className="field">Department code
          <input value={department} onChange={event => setDepartment(event.target.value)} />
        </label>
        <button className="btn-primary" disabled={busy}>Search staff</button>
        <button type="button" disabled={busy} onClick={showRoster}>View 7-day roster</button>
      </form>
      {busy && <p role="status">Loading Staff/HR data…</p>}
      {error && <p role="alert" className="alert alert-error">{error}</p>}
      {directory && <>
        <p role="status">{directory.total ? `${directory.total} matching staff · Page ${directory.page}` : "No matching staff found."}</p>
        {directory.items.map(person => <StaffRow key={person.staffNumber} person={person} />)}
        {directory.total > directory.pageSize && <div className="actions">
          <button disabled={directory.page <= 1} onClick={() => search(Number(directory.page) - 1)}>Previous</button>
          <button disabled={directory.page * directory.pageSize >= directory.total} onClick={() => search(Number(directory.page) + 1)}>Next</button>
        </div>}
      </>}
      {shifts && <>
        <h3>Seven days starting today (UTC)</h3>
        {shifts.length === 0 ? <p role="status">Staff/HR returned no shifts for this period.</p> : <>
          <p>Shift times appear in your local time zone.</p>
          {shifts.map(shift => <article className="card" key={shift.rosterEntryId}>
            <strong>{shift.staffName}</strong> · {shift.staffNumber}
            <p>{shift.serviceName} · {shift.status}</p>
            <p>{formatDate(shift.shiftStart)} – {formatDate(shift.shiftEnd)}</p>
          </article>)}
        </>}
      </>}
    </section>
  );
}
