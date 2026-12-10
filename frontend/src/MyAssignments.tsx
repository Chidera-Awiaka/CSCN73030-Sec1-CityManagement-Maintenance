import { useEffect, useState } from "react";
import { API_BASE, type Intervention } from "./api";
import CloseInterventionPanel from "./CloseInterventionPanel";

/** Technicians available for assignment (same sample list as MNT-05). */
const TECHNICIANS = [
  { id: 101, name: "Alex Technician" },
  { id: 102, name: "Sam Technician" },
  { id: 103, name: "Jordan Technician" },
];

const formatDate = (value?: string | null) =>
  value ? new Date(value).toLocaleString() : "Not scheduled";

/**
 * MNT-06: a technician's personal list of assigned interventions.
 * Shows location, planned dates, instructions and priority.
 */
function MyAssignments({
  refreshKey,
  lockedTechnicianId,
  canClose = false,
}: {
  refreshKey: number;
  /** TEC-01: a signed-in technician only sees their own work. */
  lockedTechnicianId?: number | null;
  canClose?: boolean;
}) {
  const [technicianId, setTechnicianId] = useState(String(lockedTechnicianId ?? 101));
  const [staff, setStaff] = useState<{ staffNumber: string; displayName: string }[]>([]);
  const [reload, setReload] = useState(0);
  const [items, setItems] = useState<Intervention[]>([]);
  const [error, setError] = useState("");

  useEffect(() => {
    const load = async () => {
      const path = technicianId.startsWith("STF-") ? `staff/${encodeURIComponent(technicianId)}` : technicianId;
      const response = await fetch(`${API_BASE}/interventions/assigned/${path}`);
      if (!response.ok) {
        setError(`Could not load assignments (HTTP ${response.status}).`);
        setItems([]);
        return;
      }
      setError("");
      setItems(await response.json());
    };
    load();
  }, [technicianId, refreshKey, reload]);

  useEffect(() => {
    async function loadStaff() {
      try {
        const all: { staffNumber: string; displayName: string }[] = [];
        let total = 0;
        let page = 1;
        do {
          const response = await fetch(`${API_BASE}/staff/hr?department=MNT&page=${page++}&pageSize=100`);
          if (!response.ok) return;
          const data = await response.json();
          if (!Array.isArray(data.items) || !Number.isFinite(Number(data.total)) || (data.items.length === 0 && all.length < Number(data.total))) return;
          all.push(...data.items);
          total = Number(data.total);
        } while (all.length < total);
        setStaff(all);
      } catch { /* Staff choices appear when the directory is reachable. */ }
    }
    void loadStaff();
  }, []);

  return (
    <div style={{ border: "1px solid #ccc", padding: "20px", marginBottom: "20px" }}>
      <h2>My Assigned Interventions</h2>
      {lockedTechnicianId == null && <label>
        Technician{" "}
        <select value={technicianId} onChange={(e) => setTechnicianId(e.target.value)}>
          <optgroup label="Maintenance staff">
            {staff.map(person => <option key={person.staffNumber} value={person.staffNumber}>{person.displayName} ({person.staffNumber})</option>)}
          </optgroup>
          <optgroup label="Demo technicians">
          {TECHNICIANS.map((t) => (
            <option key={t.id} value={t.id}>{t.name} ({t.id})</option>
          ))}
          </optgroup>
        </select>
      </label>}

      {error && <p style={{ color: "red" }}>{error}</p>}
      {!error && items.length === 0 && <p>No open interventions are assigned to you.</p>}

      <ul>
        {items.map((i) => (
          <li key={i.id} style={{ marginBottom: "10px", textAlign: "left" }}>
            <strong>#{i.id} {i.description}</strong> — {i.priority} priority, {i.status}
            <br />
            Location: {i.location}
            <br />
            Planned: {formatDate(i.plannedStartDate)} → {formatDate(i.plannedEndDate)}
            <br />
            Instructions: {i.instructions || "None"}
            {canClose && <CloseInterventionPanel intervention={i} onClosed={() => setReload((r) => r + 1)} />}
          </li>
        ))}
      </ul>
    </div>
  );
}

export default MyAssignments;
