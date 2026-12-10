# Maintenance API documentation

- `maintenance-v1.json` is an exported OpenAPI document. Share this file with the other teams now, even before the API is hosted. It describes the current routes and request schemas; a local `localhost` URL is not a callable shared API.
- Run the API locally and browse `http://localhost:5164/swagger` for interactive documentation. The JSON is at `http://localhost:5164/openapi/v1.json`.
- After route or DTO changes, refresh the exported file from the running API with `Invoke-WebRequest http://localhost:5164/openapi/v1.json -OutFile docs/openapi/maintenance-v1.json` from the repository root, then review its diff.
- The proposed inter-service message formats and validation rules are in [`../integration-contracts.md`](../integration-contracts.md). The Integrations tab indicates which connections are live or pending.

The Swagger **Try it out** button sends requests to the running API and may change its data. The `X-Source-Service` header is a prototype sender label, not a secure credential.
