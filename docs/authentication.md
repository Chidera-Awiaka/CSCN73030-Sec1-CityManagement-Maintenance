# Authentication and roles (TEC-01)

Every Maintenance API endpoint now requires a signed-in user, and each endpoint checks the
user's role against the TEC-01 permission rules in `src/services/Maintenance.Security`.

## How it works

1. The user signs in on the front end (or calls `POST /api/auth/login`).
2. The API checks the password against a PBKDF2 hash (SHA-256, 100,000 iterations, random salt).
   Plain-text passwords are never stored.
3. The API returns a signed access token (JWT format, HS256, 8-hour lifetime) carrying the TEC-01 claims:
   user ID (`NameIdentifier`), name, role, and `service_access = Maintenance`.
4. The front end sends `Authorization: Bearer <token>` with every request.
5. `TokenAuthenticationHandler` validates the signature, issuer and expiry. Each endpoint has a policy
   (`[Authorize(Policy = ...)]`), and the policy calls `MaintenanceAuthorization.Can(user, permission)`.
6. The audit history (TEC-05) records the signed-in user's ID as the actor.

| Response | Meaning |
|---|---|
| 401 | Not signed in, or the token is missing, invalid or expired |
| 403 | Signed in, but the role is not allowed to do this |

## Demo accounts (test values only)

| Username | Password | Role | Notes |
|---|---|---|---|
| `manager` | `Manager#2026` | Maintenance.Manager | Full access, including priority changes |
| `agent` | `Agent#2026` | Maintenance.Agent | Reviews reports and plans work; cannot change priority or close |
| `alex` | `Tech#2026` | Maintenance.Technician | Technician 101: sees only their own assignments |
| `sam` | `Tech#2026` | Maintenance.Technician | Technician 102 |

Accounts live in `appsettings.json` under `Auth:Users` (hashes only). To add a user, create a hash with
`PasswordHasher.Hash("password")` and add an entry. The signing key is in `appsettings.Development.json`
for local use; any other environment must set `Auth__SigningKey` (32+ characters) as an environment variable.

## Permission matrix

| Permission | Agent | Manager | Technician | Endpoints |
|---|:-:|:-:|:-:|---|
| CreateIntervention | ✓ | ✓ | | `POST /api/interventions` |
| ViewAllInterventions | ✓ | ✓ | | `GET /api/interventions` |
| UpdatePriority | | ✓ | | `PUT /api/interventions/{id}/priority` |
| ManageInterventions | ✓ | ✓ | | schedule, assign, property links, notices, security requests, budget, transit links, exchange retries |
| ReviewExternalReports | ✓ | ✓ | | incident reports and weather alerts (view, accept, reject, assess, act) |
| UpdateStatus | ✓ | ✓ | ✓ | `PUT /api/interventions/{id}/status` |
| CloseIntervention | | ✓ | ✓ | `PUT /api/interventions/{id}/close` |
| ViewAssignments | ✓ | ✓ | ✓ | `GET /api/interventions/assigned/{technicianId}` (technicians: own ID only), `GET /api/interventions/{id}` |
| ViewOperations | ✓ | ✓ | ✓ | properties, staff, routes, notices, budget view, exchanges, audit |

## Partner (service-to-service) endpoints

Other City Management services send us messages, so these stay open without a user sign-in and are
identified by the `X-Source-Service` header, as agreed in `docs/integration-contracts.md`:

- `POST /api/incident-reports` (E-services)
- `POST /api/weather-alerts` (E-services)
- `POST /api/budget/decisions` (Budget)
- `POST /api/security/responses` (Security)
- `POST /api/transit/diversions` (Public Transport)

A test (`AuthTests.EveryEndpoint_RequiresSignIn_ExceptPartnerInbound`) fails if any other endpoint is left unprotected.

## Front end

- `LoginPage.tsx` shows the sign-in form; `auth.ts` stores the session for the browser tab and adds the token to API calls.
- Tabs follow the role: technicians see **My Work** (their own assignments, with Close) and **Operations**;
  agents and managers see Incident Reports, Weather Alerts, Interventions and Operations.
- A 401 from the API (for example an expired token) signs the user out.

## Tests

`tests/Maintenance.Api.Tests/AuthTests.cs` (30 tests) and the new cases in `MaintenanceAuthorizationTests.cs` (12) cover
password hashing, token tampering and expiry, the login endpoint, the registered policies for each role,
endpoint coverage, technician ownership and the audit actor.
