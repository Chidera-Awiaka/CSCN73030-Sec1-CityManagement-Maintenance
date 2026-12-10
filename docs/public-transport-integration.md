# Public Transport integration

Source contract: the Public Transport team's `Public_Transport_Integration_Guide.md`.
Base URL: `https://rg-public-transport.azurewebsites.net/api/transport/v1/`.
Swagger: `https://rg-public-transport.azurewebsites.net/swagger`.

Maintenance's existing `POST /api/interventions/{id}/road-closures` sends an outbound
exchange to Public Transport (as well as the other selected services). When
`PublicTransport__AccessToken` contains a Registration-issued integration bearer token,
the Public Transport exchange calls `POST /api/transport/v1/road-closures`.
Without a token, the existing Public Transport mock remains in use. Keep the token
in environment settings, not source control. It must be refreshed when it expires;
automatic Registration authentication is pending their login contract and credentials.

The public reads are available without a token through Maintenance at
`GET /api/transit/live/road-closures?status=active` and
`GET /api/transit/live/vehicles`. They call Public Transport on demand and do
not cache the response.

For a live active closure, include the structured address in the Maintenance request:

```json
{
  "closureStatus": "Closed",
  "location": "123 King St N, Waterloo",
  "plannedStart": "2026-12-10T09:00:00Z",
  "address": {
    "streetNumber": "123",
    "streetName": "King St N",
    "city": "Waterloo",
    "postalCode": "N2J 2X7"
  },
  "services": ["Public Transport"]
}
```

The client sends `external_id: MNT-INTERVENTION-{id}`, `status: active`, and the
address on Closed or Updated. Reopened sends the same `external_id` with
`status: resolved` and requires no address. Public Transport returns 201 for
creation and 200 for updates. A missing address on a live active closure is
recorded as a failed exchange. Send a corrected request with the address;
retrying the old exchange repeats its old payload.
Check `GET /api/interventions/{id}/notices` and `GET /api/exchanges` for delivery.

The guide also lists public GET road closures and vehicles, plus protected GET
service status. The existing `GET /api/transit/routes` is still mock data because
this guide does not publish a routes endpoint or a matching response schema.
