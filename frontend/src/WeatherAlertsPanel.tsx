import { useCallback, useEffect, useState } from "react";
import { call, formatDate, PRIORITIES, toIso } from "./api";

function formatValidity(
  from?: string | null,
  to?: string | null
): string {
  const f = from ? formatDate(from) : "";
  const t = to ? formatDate(to) : "";
  if (!f && !t) return "not provided";
  if (f && !t) return `From ${f}`;
  if (!f && t) return `Until ${t}`;
  return `${f} to ${t}`;
}

/** Weather alert from E-services with its assessments and actions (ESV-03, ESV-04, ESV-05). */
type WeatherAlert = {
  id: number;
  externalAlertId: string;
  title: string;
  content: string;
  affectedArea?: string | null;
  severity?: string | null;
  validFrom?: string | null;
  validTo?: string | null;
  receivedAt: string;
  reviewStatus: string;
  assessments: { reviewer: string; reviewedAt: string; decision: string; rationale: string }[];
  actions: { type: string; interventionIds: number[]; notes?: string | null; actor: string; takenAt: string }[];
  linkedInterventionIds: number[];
};

const DECISIONS = ["Action Required", "Monitor", "No Impact"];
const ACTIONS = [
  { value: "CreateIntervention", label: "Create intervention" },
  { value: "LinkInterventions", label: "Link existing interventions" },
  { value: "NoActionRequired", label: "No action required" },
  { value: "Reschedule", label: "Reschedule linked intervention" },
  { value: "PutOnHold", label: "Put linked intervention on hold" },
];

/**
 * ESV-03: list of weather alerts received from E-services.
 * ESV-04: record an assessment (reviewer, decision, rationale) and set the review state.
 * ESV-05: act on an alert; every decision stays attached to the alert.
 */
function WeatherAlertsPanel({ onInterventionsChanged }: { onInterventionsChanged: () => void }) {
  const [alerts, setAlerts] = useState<WeatherAlert[]>([]);
  const [filter, setFilter] = useState("");
  const [message, setMessage] = useState("");
  const [error, setError] = useState("");

  const load = useCallback(async () => {
    const query = filter ? `?reviewStatus=${encodeURIComponent(filter)}` : "";
    const result = await call<WeatherAlert[]>("GET", `/weather-alerts${query}`);
    if (result.ok) {
      setAlerts(result.data ?? []);
    } else {
      setError(result.error ?? "");
    }
  }, [filter]);

  useEffect(() => {
    load();
  }, [load]);

  const report = async (ok: boolean, okText: string, errorText?: string, interventionsChanged = false) => {
    setMessage(ok ? okText : "");
    setError(ok ? "" : errorText ?? "Request failed.");
    if (ok) {
      await load();
      if (interventionsChanged) onInterventionsChanged();
    }
  };

  return (
    <section className="panel" aria-labelledby="weather-alerts-heading">
      <div className="panel-header">
        <h2 id="weather-alerts-heading">Weather Alerts (E-services)</h2>
        <p>Assess each alert, then record the action taken on interventions.</p>
      </div>

      <div className="toolbar">
        <label className="field">
          Show
          <select value={filter} onChange={(e) => setFilter(e.target.value)}>
            <option value="">All alerts</option>
            <option value="Awaiting Review">Awaiting Review</option>
            <option value="Reviewed">Reviewed</option>
          </select>
        </label>
        <button type="button" onClick={load}>
          Refresh
        </button>
      </div>

      {message && (
        <p role="status" className="alert alert-success">
          {message}
        </p>
      )}
      {error && (
        <p role="alert" className="alert alert-error">
          {error}
        </p>
      )}
      {alerts.length === 0 && <p className="empty">No weather alerts.</p>}

      {alerts.map((alert) => (
        <AlertCard key={alert.id} alert={alert} report={report} />
      ))}
    </section>
  );
}

type Reporter = (ok: boolean, okText: string, errorText?: string, interventionsChanged?: boolean) => Promise<void>;

function AlertCard({ alert, report }: { alert: WeatherAlert; report: Reporter }) {
  const [decision, setDecision] = useState("Action Required");
  const [rationale, setRationale] = useState("");
  const [actionType, setActionType] = useState("CreateIntervention");
  const [ids, setIds] = useState("");
  const [priority, setPriority] = useState("High");
  const [notes, setNotes] = useState("");
  const [start, setStart] = useState("");
  const [end, setEnd] = useState("");

  const assess = async () => {
    const r = await call("POST", `/weather-alerts/${alert.id}/assessments`, { decision, rationale });
    await report(r.ok, `Assessment recorded for alert #${alert.id}.`, r.error);
    if (r.ok) setRationale("");
  };

  const reopen = async () => {
    const r = await call("PUT", `/weather-alerts/${alert.id}/review-status`, { reviewStatus: "Awaiting Review" });
    await report(r.ok, `Alert #${alert.id} is awaiting review again.`, r.error);
  };

  const act = async () => {
    const interventionIds = ids.split(",").map((x) => Number(x.trim())).filter((x) => x > 0);
    const body = {
      type: actionType,
      notes: notes || null,
      priority,
      interventionIds,
      interventionId: interventionIds[0] ?? null,
      plannedStartDate: toIso(start),
      plannedEndDate: toIso(end),
    };
    const r = await call("POST", `/weather-alerts/${alert.id}/actions`, body);
    await report(r.ok, `Action recorded on alert #${alert.id}.`, r.error, actionType !== "NoActionRequired");
    if (r.ok) {
      setNotes("");
      setIds("");
    }
  };

  const needsIds = actionType === "LinkInterventions";
  const needsOne = actionType === "Reschedule" || actionType === "PutOnHold";
  const reviewed = alert.reviewStatus === "Reviewed";

  return (
    <article className="card">
      <div className="card-top">
        <h3>
          #{alert.id} {alert.title}
        </h3>
        <span className={`badge ${reviewed ? "badge-accepted" : "badge-pending"}`}>
          {alert.reviewStatus}
        </span>
      </div>

      <p className="card-text">{alert.content}</p>

      <dl className="meta">
        <div>
          <dt>Severity</dt>
          <dd>{alert.severity ?? "not provided"}</dd>
        </div>
        <div>
          <dt>Affected area</dt>
          <dd>{alert.affectedArea ?? "not provided"}</dd>
        </div>
        <div>
          <dt>Valid</dt>
          <dd>{formatValidity(alert.validFrom, alert.validTo)}</dd>
        </div>
        <div>
          <dt>E-services ID</dt>
          <dd>{alert.externalAlertId}</dd>
        </div>
        <div>
          <dt>Received</dt>
          <dd>{formatDate(alert.receivedAt)}</dd>
        </div>
        <div>
          <dt>Linked interventions</dt>
          <dd>
            {alert.linkedInterventionIds.length
              ? alert.linkedInterventionIds.map((i) => `#${i}`).join(", ")
              : "none"}
          </dd>
        </div>
      </dl>

      <details className="history">
        <summary>
          History ({alert.assessments.length} assessment(s), {alert.actions.length} action(s))
        </summary>
        <ul>
          {alert.assessments.map((a, i) => (
            <li key={`a${i}`}>
              {formatDate(a.reviewedAt)} - <strong>{a.decision}</strong> by {a.reviewer}: {a.rationale}
            </li>
          ))}
          {alert.actions.map((a, i) => (
            <li key={`x${i}`}>
              {formatDate(a.takenAt)} - <strong>{a.type}</strong>
              {a.interventionIds.length ? ` [${a.interventionIds.map((x) => `#${x}`).join(", ")}]` : ""} by {a.actor}
              {a.notes ? `: ${a.notes}` : ""}
            </li>
          ))}
        </ul>
      </details>

      <div className="actions">
        <span className="actions-label">Assess</span>
        <label className="field">
          Decision
          <select value={decision} onChange={(e) => setDecision(e.target.value)}>
            {DECISIONS.map((d) => (
              <option key={d}>{d}</option>
            ))}
          </select>
        </label>
        <label className="field grow">
          Rationale *
          <input
            placeholder="Rationale (required)"
            value={rationale}
            onChange={(e) => setRationale(e.target.value)}
          />
        </label>
        <button type="button" className="btn-primary" onClick={assess}>
          Record assessment
        </button>
        {reviewed && (
          <button type="button" onClick={reopen}>
            Mark awaiting review
          </button>
        )}
      </div>

      <div className="actions">
        <span className="actions-label">Act</span>
        <label className="field">
          Action
          <select value={actionType} onChange={(e) => setActionType(e.target.value)}>
            {ACTIONS.map((a) => (
              <option key={a.value} value={a.value}>
                {a.label}
              </option>
            ))}
          </select>
        </label>

        {actionType === "CreateIntervention" && (
          <label className="field">
            Priority
            <select value={priority} onChange={(e) => setPriority(e.target.value)}>
              {PRIORITIES.map((p) => (
                <option key={p}>{p}</option>
              ))}
            </select>
          </label>
        )}

        {(needsIds || needsOne) && (
          <label className="field">
            {needsIds ? "Intervention IDs" : "Intervention ID"}
            <input
              placeholder={needsIds ? "e.g. 1, 2" : "Linked intervention ID"}
              value={ids}
              onChange={(e) => setIds(e.target.value)}
            />
          </label>
        )}

        {actionType === "Reschedule" && (
          <>
            <label className="field">
              Planned start
              <input type="datetime-local" value={start} onChange={(e) => setStart(e.target.value)} />
            </label>
            <label className="field">
              Planned end
              <input type="datetime-local" value={end} onChange={(e) => setEnd(e.target.value)} />
            </label>
          </>
        )}

        <label className="field grow">
          {actionType === "NoActionRequired" ? "Reason *" : "Notes"}
          <input
            placeholder={actionType === "NoActionRequired" ? "Reason (required)" : "Notes (optional)"}
            value={notes}
            onChange={(e) => setNotes(e.target.value)}
          />
        </label>

        <button type="button" className="btn-primary" onClick={act}>
          Record action
        </button>
      </div>
    </article>
  );
}

export default WeatherAlertsPanel;