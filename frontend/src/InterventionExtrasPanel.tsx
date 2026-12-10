import { useCallback, useState } from "react";
import { call, formatDate, toIso, type Intervention } from "./api";

type Delivery = {
  service: string;
  exchangeId: number;
  status: string;
  reference?: string | null;
  error?: string | null;
};

type Notice = {
  id: number;
  kind: string;
  summary: string;
  sentBy: string;
  createdAt: string;
  deliveries: Delivery[];
};

type SecurityRequest = {
  id: number;
  reason: string;
  location: string;
  periodStart: string;
  periodEnd: string;
  transmissionStatus: string;
  transmissionError?: string | null;
  exchangeId: number;
  securityReference?: string | null;
  response?: {
    outcome: string;
    comments?: string | null;
    respondedBy?: string | null;
    receivedAt: string;
  } | null;
};

type Comparison = {
  estimatedTotal?: number | null;
  actualCost?: number | null;
  difference?: number | null;
  differencePercent?: number | null;
  available: boolean;
  message?: string | null;
};

type Conflicts = {
  conflicts: {
    interventionId: number;
    description: string;
    plannedStartDate: string;
    plannedEndDate: string;
  }[];
  scope: string;
};

type Utility = {
  provider: string;
  shutoffLocation?: string | null;
  notes?: string | null;
};

type Utilities = {
  propertyId: string;
  water?: Utility | null;
  electricity?: Utility | null;
  gas?: Utility | null;
  missingUtilities: string[];
};

type Diversion = {
  id: number;
  externalReference: string;
  affectedRoutes: string[];
  description: string;
  effectiveFrom: string;
  effectiveTo?: string | null;
};

const money = (value?: number | null) =>
  value == null ? "—" : `$${value.toFixed(2)}`;

const SERVICES = ["E-services", "Security", "Public Transport"];

const FINANCE_GUID =
  /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;

const box = {
  borderTop: "1px dashed #aaa",
  marginTop: "10px",
  paddingTop: "10px",
  textAlign: "left",
} as const;

/**
 * Sprint 3 tools for one intervention: budget, staffing conflicts, utilities,
 * closures, security requests, service disruptions, exchanges, and diversions.
 */
function InterventionExtrasPanel({
  intervention,
  onChanged,
}: {
  intervention: Intervention;
  onChanged: () => void;
}) {
  const [open, setOpen] = useState(false);
  const [message, setMessage] = useState("");
  const [error, setError] = useState("");

  const [repair, setRepair] = useState(
    String(intervention.costEstimate?.repairCost ?? ""),
  );
  const [material, setMaterial] = useState(
    String(intervention.costEstimate?.materialCost ?? ""),
  );
  const [equipment, setEquipment] = useState(
    String(intervention.costEstimate?.equipmentCost ?? ""),
  );
  const [comparison, setComparison] = useState<Comparison | null>(null);
  const [refreshingBudget, setRefreshingBudget] = useState(false);

  const [conflicts, setConflicts] = useState<Conflicts | null>(null);
  const [utilities, setUtilities] = useState<Utilities[]>([]);
  const [notices, setNotices] = useState<Notice[]>([]);
  const [requests, setRequests] = useState<SecurityRequest[]>([]);
  const [diversions, setDiversions] = useState<Diversion[]>([]);

  const [closureStatus, setClosureStatus] = useState("Closed");
  const [closureStart, setClosureStart] = useState("");
  const [closureEnd, setClosureEnd] = useState("");
  const [services, setServices] = useState<string[]>(SERVICES);

  const [reason, setReason] = useState("");
  const [secStart, setSecStart] = useState("");
  const [secEnd, setSecEnd] = useState("");

  const [disruptionType, setDisruptionType] = useState("Water");
  const [updateType, setUpdateType] = useState("New");
  const [disStart, setDisStart] = useState("");
  const [disEnd, setDisEnd] = useState("");

  const id = intervention.id;
  const total =
    (Number(repair) || 0) + (Number(material) || 0) + (Number(equipment) || 0);

  const budgetStatus = intervention.budgetStatus ?? "Not Submitted";
  const budgetReference = intervention.budgetRequestReference;
  const budgetDecision = intervention.budgetDecision;
  const canRefreshBudget =
    budgetStatus === "Pending" && FINANCE_GUID.test(budgetReference ?? "");

  const load = useCallback(async () => {
    const [c, conf, n, r, d] = await Promise.all([
      call<Comparison>("GET", `/interventions/${id}/budget/comparison`),
      call<Conflicts>("GET", `/interventions/${id}/conflicts`),
      call<Notice[]>("GET", `/interventions/${id}/notices`),
      call<SecurityRequest[]>("GET", `/interventions/${id}/security-requests`),
      call<Diversion[]>("GET", `/transit/diversions?interventionId=${id}`),
    ]);

    setComparison(c.data ?? null);
    setConflicts(conf.data ?? null);
    setNotices(n.data ?? []);
    setRequests(r.data ?? []);
    setDiversions(d.data ?? []);

    const util = await Promise.all(
      (intervention.linkedPropertyIds ?? []).map((propertyId) =>
        call<Utilities>(
          "GET",
          `/properties/${encodeURIComponent(propertyId)}/utilities`,
        ),
      ),
    );

    setUtilities(
      util.filter((u) => u.ok && u.data).map((u) => u.data as Utilities),
    );
  }, [id, intervention.linkedPropertyIds]);

  const done = async (ok: boolean, okText: string, err?: string) => {
    setMessage(ok ? okText : "");
    setError(ok ? "" : (err ?? "Request failed."));
    await load();
    onChanged();
  };

  const saveEstimate = async () => {
    const result = await call("PUT", `/interventions/${id}/budget/estimate`, {
      repairCost: Number(repair) || 0,
      materialCost: Number(material) || 0,
      equipmentCost: Number(equipment) || 0,
    });
    await done(result.ok, "Estimate saved.", result.error);
  };

  const submitBudget = async () => {
    const result = await call<{ alreadySubmitted: boolean }>(
      "POST",
      `/interventions/${id}/budget/submit`,
    );
    const text = result.data?.alreadySubmitted
      ? "This estimate was already submitted."
      : "Submitted to Budget (status Pending).";

    await done(result.ok, text, result.error);
  };

  const refreshBudget = async () => {
    setRefreshingBudget(true);
    try {
      const result = await call<{ budgetStatus: string }>(
        "POST",
        `/interventions/${id}/budget/refresh`,
      );

      setError(
        result.ok
          ? ""
          : (result.error ?? "Could not refresh the budget status."),
      );
      setMessage(
        result.ok
          ? `Finance status: ${result.data?.budgetStatus ?? "updated"}.`
          : "",
      );

      if (result.ok) {
        onChanged();
      }
    } finally {
      setRefreshingBudget(false);
    }
  };

  const sendClosure = async () => {
    const result = await call<{ duplicate: boolean; allDelivered: boolean }>(
      "POST",
      `/interventions/${id}/road-closures`,
      {
        closureStatus,
        plannedStart: toIso(closureStart),
        plannedEnd: toIso(closureEnd),
        services,
      },
    );

    const text = result.data?.duplicate
      ? "Already sent - no duplicate."
      : result.data?.allDelivered
        ? "Road closure sent."
        : "Sent - some deliveries failed (retry below).";

    await done(result.ok, text, result.error);
  };

  const sendWorkStatus = async () => {
    const result = await call(
      "POST",
      `/interventions/${id}/work-status-updates`,
      {},
    );
    await done(result.ok, "Work status sent to Security.", result.error);
  };

  const requestSecurity = async () => {
    const result = await call(
      "POST",
      `/interventions/${id}/security-requests`,
      {
        reason,
        periodStart: toIso(secStart),
        periodEnd: toIso(secEnd),
      },
    );
    await done(result.ok, "Assistance request created.", result.error);

    if (result.ok) setReason("");
  };

  const sendDisruption = async () => {
    const result = await call(
      "POST",
      `/interventions/${id}/property-disruptions`,
      {
        disruptionType,
        updateType,
        periodStart: toIso(disStart),
        periodEnd: toIso(disEnd),
      },
    );
    await done(
      result.ok,
      "Disruption sent to the Property Registry.",
      result.error,
    );
  };

  const retry = async (exchangeId: number) => {
    const result = await call<{ succeeded: boolean }>(
      "POST",
      `/exchanges/${exchangeId}/retry`,
    );
    await done(
      result.ok && !!result.data?.succeeded,
      "Retry succeeded.",
      result.error ?? "Retry failed - the service is still unavailable.",
    );
  };

  const toggleService = (service: string) =>
    setServices((current) =>
      current.includes(service)
        ? current.filter((item) => item !== service)
        : [...current, service],
    );

  return (
    <details
      style={box}
      onToggle={(event) => {
        const isOpen = event.currentTarget.open;
        setOpen(isOpen);
        if (isOpen) void load();
      }}
    >
      <summary>
        <strong>Budget, closures &amp; coordination</strong> — budget status:{" "}
        {budgetStatus}
      </summary>

      {open && (
        <>
          {message && <p style={{ color: "green" }}>{message}</p>}
          {error && <p style={{ color: "red" }}>{error}</p>}

          <h4>Budget (BUD-01 – BUD-05)</h4>
          <p>
            Repair $
            <input
              type="number"
              min="0"
              value={repair}
              onChange={(event) => setRepair(event.target.value)}
              style={{ width: 90 }}
            />{" "}
            Material $
            <input
              type="number"
              min="0"
              value={material}
              onChange={(event) => setMaterial(event.target.value)}
              style={{ width: 90 }}
            />{" "}
            Equipment $
            <input
              type="number"
              min="0"
              value={equipment}
              onChange={(event) => setEquipment(event.target.value)}
              style={{ width: 90 }}
            />{" "}
            <strong>Total {money(total)}</strong>{" "}
            <button type="button" onClick={saveEstimate}>
              Save estimate
            </button>{" "}
            <button
              type="button"
              onClick={submitBudget}
              disabled={
                !intervention.costEstimate ||
                budgetStatus === "Pending" ||
                budgetStatus === "Approved"
              }
            >
              Submit to Budget
            </button>
          </p>

          <p>
            Status: <strong>{budgetStatus}</strong>
            {budgetReference && ` · Budget reference ${budgetReference}`}
            {budgetDecision && (
              <>
                {` · ${budgetDecision.decision}`}
                {budgetDecision.approvedAmount != null &&
                  ` (${money(budgetDecision.approvedAmount)})`}
                {budgetDecision.decidedBy && ` by ${budgetDecision.decidedBy}`}
                {budgetDecision.comments && `: ${budgetDecision.comments}`}
              </>
            )}
            {canRefreshBudget && (
              <>
                {" "}
                <button
                  type="button"
                  onClick={refreshBudget}
                  disabled={refreshingBudget}
                >
                  {refreshingBudget
                    ? "Checking Finance…"
                    : "Refresh budget status"}
                </button>
              </>
            )}
          </p>

          {comparison && (
            <p>
              Estimated vs actual:{" "}
              {comparison.available
                ? `${money(comparison.estimatedTotal)} vs ${money(comparison.actualCost)} → difference ${money(comparison.difference)} (${comparison.differencePercent ?? "—"}%)`
                : comparison.message}
            </p>
          )}

          <h4>Technician overlaps (STF-02)</h4>
          {conflicts && conflicts.conflicts.length > 0 ? (
            <ul style={{ color: "#c60" }}>
              {conflicts.conflicts.map((conflict) => (
                <li key={conflict.interventionId}>
                  ⚠ Overlaps #{conflict.interventionId} {conflict.description} (
                  {formatDate(conflict.plannedStartDate)} –{" "}
                  {formatDate(conflict.plannedEndDate)})
                </li>
              ))}
            </ul>
          ) : (
            <p>No overlapping assignments.</p>
          )}
          {conflicts && (
            <p>
              <small>{conflicts.scope}</small>
            </p>
          )}

          <h4>Utilities of linked properties (REG-03)</h4>
          {utilities.length === 0 && (
            <p>Link a property to see its utilities.</p>
          )}
          {utilities.map((u) => (
            <p key={u.propertyId}>
              <strong>{u.propertyId}</strong> — Water:{" "}
              {u.water
                ? `${u.water.provider}${u.water.shutoffLocation ? `, shut-off ${u.water.shutoffLocation}` : ""}`
                : "not supplied"}{" "}
              · Electricity:{" "}
              {u.electricity
                ? `${u.electricity.provider}${u.electricity.shutoffLocation ? `, shut-off ${u.electricity.shutoffLocation}` : ""}`
                : "not supplied"}{" "}
              · Gas:{" "}
              {u.gas
                ? `${u.gas.provider}${u.gas.shutoffLocation ? `, shut-off ${u.gas.shutoffLocation}` : ""}`
                : "not supplied"}
              {u.missingUtilities.length > 0 && (
                <em> (missing: {u.missingUtilities.join(", ")})</em>
              )}
            </p>
          ))}

          <h4>Road closure (ESV-06, SEC-03, TRP-02)</h4>
          <p>
            <select
              value={closureStatus}
              onChange={(event) => setClosureStatus(event.target.value)}
            >
              <option>Closed</option>
              <option>Updated</option>
              <option>Reopened</option>
            </select>{" "}
            <input
              type="datetime-local"
              value={closureStart}
              onChange={(event) => setClosureStart(event.target.value)}
              title="Planned start (defaults to schedule)"
            />{" "}
            <input
              type="datetime-local"
              value={closureEnd}
              onChange={(event) => setClosureEnd(event.target.value)}
              title="Planned end (defaults to schedule)"
            />{" "}
            {SERVICES.map((service) => (
              <label key={service}>
                <input
                  type="checkbox"
                  checked={services.includes(service)}
                  onChange={() => toggleService(service)}
                />{" "}
                {service}{" "}
              </label>
            ))}
            <button onClick={sendClosure}>Send</button>{" "}
            <button onClick={sendWorkStatus}>
              Send work status to Security
            </button>
          </p>

          <h4>Security assistance (SEC-01, SEC-02)</h4>
          <p>
            <input
              placeholder="Reason"
              value={reason}
              onChange={(event) => setReason(event.target.value)}
            />{" "}
            <input
              type="datetime-local"
              value={secStart}
              onChange={(event) => setSecStart(event.target.value)}
            />{" "}
            <input
              type="datetime-local"
              value={secEnd}
              onChange={(event) => setSecEnd(event.target.value)}
            />{" "}
            <button onClick={requestSecurity}>Request assistance</button>
          </p>
          <ul>
            {requests.map((request) => (
              <li key={request.id}>
                #{request.id} {request.reason} (
                {formatDate(request.periodStart)} –{" "}
                {formatDate(request.periodEnd)}) — transmission{" "}
                <strong>{request.transmissionStatus}</strong>
                {request.securityReference && ` (${request.securityReference})`}
                {request.transmissionStatus === "Failed" && (
                  <>
                    {" "}
                    {request.transmissionError}{" "}
                    <button onClick={() => retry(request.exchangeId)}>
                      Retry
                    </button>
                  </>
                )}{" "}
                — response:{" "}
                {request.response
                  ? `${request.response.outcome}${request.response.respondedBy ? ` by ${request.response.respondedBy}` : ""}${request.response.comments ? `: ${request.response.comments}` : ""}`
                  : "waiting for Security"}
              </li>
            ))}
          </ul>

          <h4>Property service disruption (REG-04)</h4>
          <p>
            <select
              value={disruptionType}
              onChange={(event) => setDisruptionType(event.target.value)}
            >
              {["Water", "Electricity", "Gas", "Access", "Other"].map(
                (type) => (
                  <option key={type}>{type}</option>
                ),
              )}
            </select>{" "}
            <select
              value={updateType}
              onChange={(event) => setUpdateType(event.target.value)}
            >
              {["New", "Update", "Restored"].map((type) => (
                <option key={type}>{type}</option>
              ))}
            </select>{" "}
            <input
              type="datetime-local"
              value={disStart}
              onChange={(event) => setDisStart(event.target.value)}
            />{" "}
            <input
              type="datetime-local"
              value={disEnd}
              onChange={(event) => setDisEnd(event.target.value)}
            />{" "}
            <button onClick={sendDisruption}>Send to Property Registry</button>
          </p>

          <h4>Messages sent (TEC-04)</h4>
          {notices.length === 0 && <p>None yet.</p>}
          <ul>
            {notices.map((notice) => (
              <li key={notice.id}>
                {formatDate(notice.createdAt)} — {notice.kind}: {notice.summary}{" "}
                —{" "}
                {notice.deliveries.map((delivery) => (
                  <span key={delivery.service}>
                    {delivery.service}:{" "}
                    <strong
                      style={{
                        color:
                          delivery.status === "Succeeded" ? "green" : "red",
                      }}
                    >
                      {delivery.status}
                    </strong>
                    {delivery.status === "Failed" && (
                      <button onClick={() => retry(delivery.exchangeId)}>
                        Retry
                      </button>
                    )}{" "}
                  </span>
                ))}
              </li>
            ))}
          </ul>

          <h4>Route changes linked (TRP-03)</h4>
          {diversions.length === 0 ? (
            <p>None linked.</p>
          ) : (
            <ul>
              {diversions.map((diversion) => (
                <li key={diversion.id}>
                  {diversion.externalReference}: routes{" "}
                  {diversion.affectedRoutes.join(", ")} —{" "}
                  {diversion.description} ({formatDate(diversion.effectiveFrom)}{" "}
                  – {formatDate(diversion.effectiveTo, "open-ended")})
                </li>
              ))}
            </ul>
          )}
        </>
      )}
    </details>
  );
}

export default InterventionExtrasPanel;
