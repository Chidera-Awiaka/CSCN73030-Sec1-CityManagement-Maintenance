# Staff/HR integration

The Staff/HR team publishes its OpenAPI contract at
`https://cmes-staffhr-api-gtofz7g3n2z56.azurewebsites.net/openapi/v1.json`.
The deployed service URL is `https://cmes-staffhr-api-gtofz7g3n2z56.azurewebsites.net/`.

The Staff/HR team confirmed that the current deployment accepts these reads
without a token. Maintenance sends no authorization header or caller cookies.

In **Operations → Staff**, select **Search staff** with both fields blank to
list everyone, or filter by name, staff number or department code. Each result
links to the profile and offers a duty eligibility check across services.
**View 7-day roster** shows all shifts in the default window. An empty list
means HR returned no shifts in that window.

| Maintenance route | Staff/HR operation | Purpose |
| --- | --- | --- |
| `GET /api/staff/hr?q=&department=&page=1&pageSize=20` | `GET /staff?Q=&Department=&Page=1&PageSize=20` | Search staff directory |
| `GET /api/staff/hr/{staffNumber}` | `GET /staff/{staffNumber}` | Read profile |
| `GET /api/staff/hr/{staffNumber}/eligibility?service=1` | `GET /staff/{staffNumber}/eligibility?service=1` | Check duty eligibility |
| `GET /api/staff/hr/rosters?service=1&from=...&to=...` | `GET /rosters?...` | Read shifts |

The published HTTPS base URL is configured in `appsettings.json`. Override it with
`StaffHr__BaseUrl` if Staff/HR moves. Maintenance preserves a 401 or 403 returned
by HR. A missing base URL, timeout or connection failure produces 503.

To check the connection locally, restart the Maintenance API and run

```bash
curl "http://localhost:5164/api/staff/hr?page=1&pageSize=1"
```

The intervention assignment form now selects employees from the Staff/HR directory
and stores the full staff number, including leading zeros. Previously saved numeric
demo assignments remain available. Assignments are stored in Maintenance and do
not create HR shifts. HR duty eligibility and overlaps between Maintenance
interventions are separate checks.
