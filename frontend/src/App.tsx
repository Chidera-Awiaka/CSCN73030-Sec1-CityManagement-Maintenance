import { useEffect, useState } from "react";
import IncidentReportsPanel from "./IncidentReportsPanel";
import LoginPage from "./LoginPage";
import MaintenancePage from "./MaintenancePage";
import MyAssignments from "./MyAssignments";
import OperationsPanel from "./OperationsPanel";
import WeatherAlertsPanel from "./WeatherAlertsPanel";
import IntegrationsPage from "./IntegrationsPage";
import { can, getSession, onSessionChange, roleLabel, signOut, type Session } from "./auth";

/** Tabs and the TEC-01 permission each one needs. */
const TABS = [
  { id: "incidents", label: "Incident Reports", permission: "ReviewExternalReports" },
  { id: "weather", label: "Weather Alerts", permission: "ReviewExternalReports" },
  { id: "interventions", label: "Interventions", permission: "ViewAllInterventions" },
  { id: "mywork", label: "My Work", permission: "TechnicianOnly" },
  { id: "operations", label: "Operations", permission: "ViewOperations" },
  { id: "integrations", label: "Integrations", permission: "ViewOperations" },
] as const;

type TabId = (typeof TABS)[number]["id"];

function App() {
  const [session, setSession] = useState<Session | null>(getSession());
  useEffect(() => {
    const unsubscribe = onSessionChange(setSession);
    return () => {
      unsubscribe();
    };
  }, []);

  // Re-mounts the intervention list when an incident report is accepted (ESV-02)
  // or a weather alert action changes interventions (ESV-05).
  const [refreshKey, setRefreshKey] = useState(0);
  const refresh = () => setRefreshKey((k) => k + 1);
  const [tab, setTab] = useState<TabId>("incidents");

  if (!session) return <LoginPage />;

  const isTechnician = session.user.technicianId != null && !can("ViewAllInterventions");
  const visible = TABS.filter((t) => (t.permission === "TechnicianOnly" ? isTechnician : can(t.permission)));
  const active = visible.some((t) => t.id === tab) ? tab : visible[0]?.id;

  return (
    <>
      <header className="app-header">
        <div>
          <h1>City Management: Maintenance</h1>
          <p>Review E-services incidents and weather alerts, and manage interventions.</p>
        </div>
        <div className="user-box">
          <span>
            Signed in as <strong>{session.user.displayName}</strong>
          </span>
          <span className="badge badge-role">{roleLabel(session.user.role)}</span>
          <button type="button" onClick={signOut}>Sign out</button>
        </div>
      </header>

      <nav className="tabs" role="tablist" aria-label="Maintenance sections">
        {visible.map((t) => (
          <button
            key={t.id}
            type="button"
            role="tab"
            className="tab"
            aria-selected={active === t.id}
            onClick={() => setTab(t.id)}
          >
            {t.label}
          </button>
        ))}
      </nav>

      <main key={session.user.id}>
        {can("ReviewExternalReports") && (
          <>
            <div hidden={active !== "incidents"}>
              <IncidentReportsPanel onInterventionCreated={refresh} />
            </div>
            <div hidden={active !== "weather"}>
              <WeatherAlertsPanel onInterventionsChanged={refresh} />
            </div>
          </>
        )}
        {can("ViewAllInterventions") && (
          <div hidden={active !== "interventions"}>
            <MaintenancePage key={refreshKey} />
          </div>
        )}
        {isTechnician && (
          <div hidden={active !== "mywork"}>
            <MyAssignments
              refreshKey={refreshKey}
              lockedTechnicianId={session.user.technicianId}
              canClose={can("CloseIntervention")}
            />
          </div>
        )}
        {can("ViewOperations") && (
          <div hidden={active !== "operations"}>
            <OperationsPanel refreshKey={refreshKey} />
          </div>
        )}
        {can("ViewOperations") && (
          <div hidden={active !== "integrations"}>
            <IntegrationsPage />
          </div>
        )}
      </main>
    </>
  );
}

export default App;
