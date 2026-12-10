import { useState } from "react";
import IncidentReportsPanel from "./IncidentReportsPanel";
import MaintenancePage from "./MaintenancePage";
import OperationsPanel from "./OperationsPanel";
import WeatherAlertsPanel from "./WeatherAlertsPanel";
import IntegrationsPage from "./IntegrationsPage";

const TABS = [
  { id: "incidents", label: "Incident Reports" },
  { id: "weather", label: "Weather Alerts" },
  { id: "interventions", label: "Interventions" },
  { id: "operations", label: "Operations" },
  { id: "integrations", label: "Integrations" },
] as const;

type TabId = (typeof TABS)[number]["id"];

function App() {
  // Re-mounts the intervention list when an incident report is accepted (ESV-02)
  // or a weather alert action changes interventions (ESV-05).
  const [refreshKey, setRefreshKey] = useState(0);
  const refresh = () => setRefreshKey((k) => k + 1);
  const [tab, setTab] = useState<TabId>("incidents");

  return (
    <>
      <header className="app-header">
        <h1>City Management: Maintenance</h1>
        <p>Review E-services incidents and weather alerts, and manage interventions.</p>
      </header>

      <nav className="tabs" role="tablist" aria-label="Maintenance sections">
        {TABS.map((t) => (
          <button
            key={t.id}
            type="button"
            role="tab"
            className="tab"
            aria-selected={tab === t.id}
            onClick={() => setTab(t.id)}
          >
            {t.label}
          </button>
        ))}
      </nav>

      <main>
        <div hidden={tab !== "incidents"}>
          <IncidentReportsPanel onInterventionCreated={refresh} />
        </div>
        <div hidden={tab !== "weather"}>
          <WeatherAlertsPanel onInterventionsChanged={refresh} />
        </div>
        <div hidden={tab !== "interventions"}>
          <MaintenancePage key={refreshKey} />
        </div>
        <div hidden={tab !== "operations"}>
          <OperationsPanel refreshKey={refreshKey} />
        </div>
        <div hidden={tab !== "integrations"}>
          <IntegrationsPage />
        </div>
      </main>
    </>
  );
}

export default App;
