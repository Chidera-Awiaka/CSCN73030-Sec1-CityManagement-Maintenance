# Deploying Maintenance to Azure App Service

## Access needed

Azure DevOps work items and repositories do not include a hosting subscription. Ask the Project V Azure owner for an existing **App Service** and permission to deploy to it, or for a subscription/resource group where the team may create one. Record the App Service default hostname from Azure Portal → App Service → Overview. Do not guess the hostname from the app name.

The app currently targets `net9.0`, which reached end of support in November 2026. Before public deployment, move the API and tests to a supported .NET version (prefer .NET 10 LTS), install its SDK, update the OpenAPI package, and run the full test suite. Set the App Service runtime to the same version.

## Before the first public release

The current API accepts changes based on user-provided headers (`X-User-Id` and `X-Source-Service`) rather than verified identities. The project owner must configure access control and authenticate service-to-service requests before exposing write endpoints on a public host. Decide who can use the website and which services can call the callback routes. A header alone is not an API credential.

The API writes intervention and exchange state as JSON files. In App Service it stores these under `HOME/data/maintenance`, outside the deployed code, but JSON files are appropriate only for a single-instance demo. Plan a shared database before scaling or relying on this as durable production data.

## Package and deploy

1. From the repository root, run `./scripts/prepare-appservice-package.ps1`. It builds React and publishes the .NET API, then copies the website into the API's `wwwroot`. The output is `artifacts/appservice`.
2. Have the Azure owner create an Azure App Service configured for the supported .NET runtime and HTTPS. Deploy **the contents** of `artifacts/appservice` to that App Service using Azure's supported App Service deployment method. Do not deploy the entire repository or the `frontend` source directory as the web root.
3. Configure App Service environment settings: `OpenApi__Enabled=true` to expose the OpenAPI document; `Budget__BaseUrl` for the Finance API when its address is known. Keep credentials in Azure settings, not `appsettings.json` or Git.
4. Open `https://<actual-app-hostname>/` for the website, `https://<actual-app-hostname>/api/integrations/catalog` for the integration catalog, `https://<actual-app-hostname>/swagger` for the interactive documentation, and `https://<actual-app-hostname>/openapi/v1.json` for the API document.
5. Share the actual HTTPS hostname and partner-facing routes with the other teams. The local `localhost:5164` address is never the shared address.

The React build uses the same origin as the API when opened on a deployed hostname. Locally, it continues to use `http://localhost:5164/api` by default.
