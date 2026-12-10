import { useEffect, useState } from "react";
import { API_BASE } from "./api";
import "./IntegrationsPage.css";

type Route = { method: string; path: string; description: string; exampleBody: string | null };
type Partner = { name: string; status: string; summary: string; inbound: Route[]; maintenanceActions: Route[] };
type Catalog = { note: string; partners: Partner[] };

const apiOrigin = API_BASE.replace(/\/api\/?$/, "");

function CopyButton({ value, label }: { value: string; label: string }) {
  const [copied, setCopied] = useState(false);
  async function copy() {
    try {
      await navigator.clipboard.writeText(value);
      setCopied(true);
      window.setTimeout(() => setCopied(false), 1800);
    } catch {
      setCopied(false);
    }
  }
  return <button type="button" className="integration-copy" onClick={copy} aria-label={label}>{copied ? "Copied" : "Copy"}</button>;
}

function RouteList({ routes, inbound }: { routes: Route[]; inbound: boolean }) {
  if (routes.length === 0) return <p className="integration-empty">No partner-facing route in this group yet.</p>;
  return <div className="integration-routes">{routes.map((route) => {
    const path = route.path.replace("{id}", "1");
    const source = path === "/api/security/responses" ? "Security" : path === "/api/transit/diversions" ? "Public Transport" : "";
    const request = `curl -X ${route.method} "${apiOrigin}${path}"${source ? ` -H "X-Source-Service: ${source}"` : ""}${route.exampleBody ? ` -H "Content-Type: application/json" -d '${route.exampleBody}'` : ""}`;
    return <div className="integration-route" key={`${route.method}:${route.path}`}>
      <div className="integration-route-top"><span className={`integration-method method-${route.method.toLowerCase()}`}>{route.method}</span><code>{route.path}</code></div>
      <p>{route.description}</p>
      {inbound && <details><summary>Example request</summary><div className="integration-example"><pre>{request}</pre><CopyButton value={request} label={`Copy example request for ${route.path}`} /></div></details>}
    </div>;
  })}</div>;
}

export default function IntegrationsPage() {
  const [catalog, setCatalog] = useState<Catalog | null>(null);
  const [error, setError] = useState("");

  useEffect(() => {
    let active = true;
    fetch(`${API_BASE}/integrations/catalog`)
      .then(async (response) => { if (!response.ok) throw new Error(`HTTP ${response.status}`); return response.json() as Promise<Catalog>; })
      .then((data) => { if (active) setCatalog(data); })
      .catch(() => { if (active) setError("Could not load the integration catalog. Start the Maintenance API and try again."); });
    return () => { active = false; };
  }, []);

  return <section className="integrations">
    <div className="integration-hero">
      <div><span className="integration-eyebrow">PROJECT V / MAINTENANCE</span><h2>Service integrations</h2><p>One place to find the routes other teams call and the actions Maintenance starts.</p></div>
      <div className="integration-hero-meta"><span>API base address</span><div><code>{apiOrigin}</code><CopyButton value={apiOrigin} label="Copy API base address" /></div><small>{window.location.hostname === "localhost" ? "Local address. Use the deployed HTTPS address when sharing." : "Share this address with partner teams."}</small></div>
    </div>
    <div className="integration-guide"><strong>Sharing our API</strong><p>Give partner teams the deployed base address and the routes under “Teams call Maintenance.” <a href={`${apiOrigin}/swagger`} target="_blank" rel="noreferrer">Browse Swagger documentation</a> or download the <a href={`${apiOrigin}/openapi/v1.json`} target="_blank" rel="noreferrer">OpenAPI JSON</a> when documentation is enabled on the API.</p></div>
    {error && <div role="alert" className="alert alert-error">{error}</div>}
    {!catalog && !error && <p className="empty">Loading integrations…</p>}
    {catalog && <><p className="integration-note">{catalog.note}</p><div className="integration-grid">{catalog.partners.map((partner) => <article className="integration-card" key={partner.name}>
      <div className="integration-card-heading">
        <div><h3>{partner.name}</h3><p>{partner.summary}</p></div>
        <span className="integration-status" data-status={partner.status}>{partner.status}</span>
      </div>
      <div className="integration-group"><h4>Teams call Maintenance</h4><RouteList routes={partner.inbound} inbound /></div>
      <div className="integration-group"><h4>Maintenance starts</h4><RouteList routes={partner.maintenanceActions} inbound={false} /></div>
    </article>)}</div></>}
  </section>;
}
