import { useCallback, useEffect, useState } from "react";
import { can } from "./auth";
import CreateInterventionForm from "./CreateInterventionForm";
import PropertyPanel from "./PropertyPanel";
import InterventionExtrasPanel from "./InterventionExtrasPanel";
import MyAssignments from "./MyAssignments";
import CloseInterventionPanel from "./CloseInterventionPanel";
import { API_BASE, CURRENT_USER, PRIORITIES, STATUSES, errorMessage, type Intervention } from "./api";

/** STF-02: overlap warnings returned by the schedule / assign endpoints. */
const overlapText = async (response: Response) => {
  try {
    const data = await response.json();
    const warnings: string[] = data?.overlaps?.warnings ?? [];
    return warnings.length ? `\n\nWarning:\n${warnings.join("\n")}\n(${data.overlaps.scope})` : "";
  } catch {
    return "";
  }
};

function MaintenancePage() {
  const [interventions, setInterventions] = useState<Intervention[]>([]);

  // MNT-06: refreshes "My Assigned Interventions" after any change
  const [refreshKey, setRefreshKey] = useState(0);

  // MNT-02 filters
  const [priorityFilter, setPriorityFilter] = useState("");
  const [locationFilter, setLocationFilter] = useState("");
  const [statusFilter, setStatusFilter] = useState("");

  // MNT-04 schedule values
  const [startDates, setStartDates] = useState<Record<number, string>>({});
  const [endDates, setEndDates] = useState<Record<number, string>>({});

  // MNT-05 technician selection
  const [technicians, setTechnicians] = useState<Record<number, string>>({});
  const [staff, setStaff] = useState<{ staffNumber: string; displayName: string }[]>([]);
  const [staffError, setStaffError] = useState("");
  const [assignmentMessages, setAssignmentMessages] = useState<Record<number, string>>({});
  const [assigning, setAssigning] = useState<number | null>(null);

  useEffect(() => {
    const controller = new AbortController();
    async function loadStaff() {
      try {
        const people: { staffNumber: string; displayName: string }[] = [];
        let page = 1;
        let total = 0;
        do {
          const response = await fetch(`${API_BASE}/staff/hr?department=MNT&page=${page}&pageSize=100`, { signal: controller.signal });
          if (!response.ok) throw new Error("Staff/HR is unavailable. Please try again.");
          const result = await response.json();
          if (!Array.isArray(result.items) || !Number.isFinite(Number(result.total))) throw new Error("Staff/HR returned an invalid directory.");
          if (result.items.length === 0 && people.length < Number(result.total)) throw new Error("Staff/HR returned an incomplete directory.");
          people.push(...result.items);
          total = Number(result.total);
          page++;
        } while (people.length < total);
        setStaff(people);
        setStaffError("");
      } catch (error) {
        if (!controller.signal.aborted) setStaffError(error instanceof Error ? error.message : "Could not load Staff/HR.");
      }
    }
    void loadStaff();
    return () => controller.abort();
  }, []);

  const loadInterventions = useCallback(async () => {
    const params = new URLSearchParams();

    if (priorityFilter) {
      params.append("priority", priorityFilter);
    }

    if (locationFilter) {
      params.append("location", locationFilter);
    }

    if (statusFilter) {
      params.append("status", statusFilter);
    }

    const response = await fetch(`${API_BASE}/interventions?${params}`);

    const data = await response.json();

    setInterventions(data);
    setRefreshKey((k) => k + 1);
  }, [priorityFilter, locationFilter, statusFilter]);

  useEffect(() => {
    loadInterventions();
  }, [loadInterventions]);

  // MNT-03
  const updatePriority = async (id: number, priority: string) => {
    const response = await fetch(`${API_BASE}/interventions/${id}/priority`, {
      method: "PUT",
      headers: {
        "Content-Type": "application/json",
        "X-User-Id": CURRENT_USER,
      },
      body: JSON.stringify({
        priority: priority,
      }),
    });

    // TEC-01: only managers may change priority (403 otherwise).
    if (!response.ok) {
      alert(await errorMessage(response));
    }

    loadInterventions();
  };

  // MNT-07
  const updateStatus = async (id: number, status: string) => {
    const response = await fetch(`${API_BASE}/interventions/${id}/status`, {
      method: "PUT",
      headers: {
        "Content-Type": "application/json",
        "X-User-Id": CURRENT_USER,
      },
      body: JSON.stringify({
        status: status,
      }),
    });

    // BUD-04: show why the change was refused (e.g. budget not approved).
    if (!response.ok) {
      alert(await errorMessage(response));
    }

    loadInterventions();
  };

  // MNT-04
  const scheduleIntervention = async (id: number) => {
    const plannedStartDate = startDates[id];
    const plannedEndDate = endDates[id];

    if (!plannedStartDate || !plannedEndDate) {
      alert("Please select both start and end dates.");
      return;
    }

    if (new Date(plannedEndDate) < new Date(plannedStartDate)) {
      alert("End date cannot be before start date.");
      return;
    }

    const response = await fetch(`${API_BASE}/interventions/${id}/schedule`, {
      method: "PUT",
      headers: {
        "Content-Type": "application/json",
        "X-User-Id": CURRENT_USER,
      },
      body: JSON.stringify({
        plannedStartDate,
        plannedEndDate,
      }),
    });

    if (!response.ok) {
      const message = await response.text();
      alert(message || "Unable to schedule intervention.");
      return;
    }

    alert("Intervention scheduled successfully." + (await overlapText(response)));

    loadInterventions();
  };

  // MNT-05
  const assignTechnician = async (id: number) => {
    const technicianValue = technicians[id];

    if (!technicianValue) {
      alert("Please select a technician.");
      return;
    }

    setAssigning(id);
    setAssignmentMessages(previous => ({ ...previous, [id]: "" }));
    try {
    const response = await fetch(`${API_BASE}/interventions/${id}/assign-staff`, {
      method: "PUT",
      headers: {
        "Content-Type": "application/json",
        "X-User-Id": CURRENT_USER,
      },
      body: JSON.stringify({
        staffNumber: technicianValue,
      }),
    });

    if (!response.ok) {
      const message = await errorMessage(response);
      setAssignmentMessages(previous => ({ ...previous, [id]: message }));
      return;
    }

    const warning = await overlapText(response);
    await loadInterventions();
    setAssignmentMessages(previous => ({ ...previous, [id]: "Technician assigned successfully." + warning }));
    } catch {
      setAssignmentMessages(previous => ({ ...previous, [id]: "Unable to assign technician. Check your connection and try again." }));
    } finally {
      setAssigning(null);
    }
  };

  const clearFilters = () => {
    setPriorityFilter("");
    setLocationFilter("");
    setStatusFilter("");
  };

  return (
    <div style={{ padding: "30px" }}>
      <h1>Maintenance Interventions</h1>

      {/* MNT-01: create */}
      <CreateInterventionForm onCreated={loadInterventions} />

      {/* MNT-06 */}
      <MyAssignments refreshKey={refreshKey} />

      {/* MNT-02: filter */}
      <div
        style={{
          marginBottom: "20px",
          display: "flex",
          gap: "10px",
          flexWrap: "wrap",
        }}
      >
        <select
          value={priorityFilter}
          onChange={(e) => setPriorityFilter(e.target.value)}
        >
          <option value="">All priorities</option>

          {PRIORITIES.map((p) => (
            <option key={p} value={p}>
              {p}
            </option>
          ))}
        </select>

        <input
          placeholder="Filter by location"
          value={locationFilter}
          onChange={(e) => setLocationFilter(e.target.value)}
        />

        <select
          value={statusFilter}
          onChange={(e) => setStatusFilter(e.target.value)}
        >
          <option value="">All statuses</option>

          {STATUSES.map((s) => (
            <option key={s} value={s}>
              {s}
            </option>
          ))}
        </select>

        <button onClick={clearFilters}>Clear filters</button>
      </div>

      <p>{interventions.length} intervention(s) found</p>

      {interventions.map((intervention) => (
        <div
          key={intervention.id}
          style={{
            border: "1px solid #ccc",
            padding: "20px",
            marginBottom: "20px",
          }}
        >
          <h2>{intervention.description}</h2>

          <p>
            <strong>ID:</strong> {intervention.id}
          </p>

          <p>
            <strong>Location:</strong> {intervention.location}
          </p>

          <p>
            <strong>Issue Type:</strong> {intervention.issueType}
          </p>

          {/* MNT-03 */}
          <p>
            <strong>Priority:</strong> {intervention.priority}
          </p>

          <select
            value={intervention.priority}
            disabled={!can("UpdatePriority")}
            title={can("UpdatePriority") ? undefined : "Only a Maintenance manager can change priority."}
            onChange={(event) =>
              updatePriority(intervention.id, event.target.value)
            }
          >
            {PRIORITIES.map((p) => (
              <option key={p} value={p}>
                {p}
              </option>
            ))}
          </select>

          {/* MNT-07 */}
          <p>
            <strong>Status:</strong> {intervention.status}
          </p>

          <select
            value={intervention.status}
            onChange={(event) =>
              updateStatus(intervention.id, event.target.value)
            }
          >
            {STATUSES.map((s) => (
              <option key={s} value={s}>
                {s}
              </option>
            ))}
          </select>

          <hr
            style={{
              marginTop: "20px",
              marginBottom: "20px",
            }}
          />

          {/* MNT-04 */}
          <h3>Schedule Intervention</h3>

          <div
            style={{
              display: "flex",
              gap: "10px",
              flexWrap: "wrap",
              alignItems: "center",
            }}
          >
            <div>
              <label>Planned Start:</label>

              <br />

              <input
                type="datetime-local"
                value={startDates[intervention.id] || ""}
                onChange={(e) =>
                  setStartDates({
                    ...startDates,
                    [intervention.id]: e.target.value,
                  })
                }
              />
            </div>

            <div>
              <label>Planned End:</label>

              <br />

              <input
                type="datetime-local"
                value={endDates[intervention.id] || ""}
                onChange={(e) =>
                  setEndDates({
                    ...endDates,
                    [intervention.id]: e.target.value,
                  })
                }
              />
            </div>

            <button onClick={() => scheduleIntervention(intervention.id)}>
              Schedule
            </button>
          </div>

          <p>
            <strong>Current Planned Start:</strong>{" "}
            {intervention.plannedStartDate
              ? new Date(intervention.plannedStartDate).toLocaleString()
              : "Not scheduled"}
          </p>

          <p>
            <strong>Current Planned End:</strong>{" "}
            {intervention.plannedEndDate
              ? new Date(intervention.plannedEndDate).toLocaleString()
              : "Not scheduled"}
          </p>

          <hr
            style={{
              marginTop: "20px",
              marginBottom: "20px",
            }}
          />

          {/* MNT-05 */}
          <h3>Assign Technician</h3>

          <div
            style={{
              display: "flex",
              gap: "10px",
              flexWrap: "wrap",
              alignItems: "center",
            }}
          >
            <select
              value={technicians[intervention.id] || ""}
              onChange={(e) =>
                setTechnicians({
                  ...technicians,
                  [intervention.id]: e.target.value,
                })
              }
            >
              <option value="">Select Maintenance technician</option>

              {staff.map(person => <option key={person.staffNumber} value={person.staffNumber}>{person.displayName} ({person.staffNumber})</option>)}
            </select>

            <button disabled={assigning !== null || staff.length === 0} onClick={() => assignTechnician(intervention.id)}>
              {assigning === intervention.id ? "Assigning..." : "Assign Technician"}
            </button>
          </div>
          {staffError && <p role="alert">{staffError}</p>}
          {assignmentMessages[intervention.id] && <p role="status" style={{ whiteSpace: "pre-line" }}>{assignmentMessages[intervention.id]}</p>}

          <p>
            <strong>Assigned Technician:</strong>{" "}
            {intervention.assignedTechnicianName || "Not assigned"}
          </p>

          {(intervention.assignedStaffNumber || intervention.assignedTechnicianId) && (
            <p>
              <strong>Technician ID:</strong>{" "}
              {intervention.assignedStaffNumber || intervention.assignedTechnicianId}
            </p>
          )}

          {intervention.instructions && (
            <p>
              <strong>Instructions:</strong> {intervention.instructions}
            </p>
          )}

          {/* MNT-08: close the intervention */}
          {can("CloseIntervention") && <CloseInterventionPanel intervention={intervention} onClosed={loadInterventions} />}

          {/* REG-01 / REG-02: search the Property Registry and link properties */}
          <PropertyPanel interventionId={intervention.id} onChanged={loadInterventions} />

          {/* Sprint 3: budget, road closures, security, disruptions, utilities, overlaps */}
          <InterventionExtrasPanel intervention={intervention} onChanged={loadInterventions} />
        </div>
      ))}
    </div>
  );
}

export default MaintenancePage;
