# SportsTournamentPlatform — Postman

This folder contains a shareable Postman collection and a local development environment.

## Files

- `SportsTournamentPlatform.postman_collection.json` — HTTP requests for Keycloak diagnostics, Main API, ChatService message history, and Development OpenAPI documents. OAuth 2.0 Authorization Code (With PKCE) is configured at collection level with S256. `Authorize using browser` is disabled so the configured Callback URL (`{{postmanCallbackUrl}}`) remains active and editable.
- `SportsTournamentPlatform.local.postman_environment.json` — non-secret local URLs and defaults for the development setup.

## Import and configure

1. Import both JSON files into Postman.
2. Select **SportsTournamentPlatform - Local** as the active environment.
3. Confirm the local ports against the current `launchSettings.json` files:
   - Main API: `https://localhost:7166`
   - ChatService: `https://localhost:7060`
   - Keycloak: `http://localhost:8080`
4. Open the collection's **Authorization** tab and choose **Get New Access Token**. The public Keycloak client is `sports-tournament-web`; no client secret is required. Complete login in the browser, then click **Use Token**.
5. Run **00 - Keycloak / OAuth2 → Get current user (UserInfo)** to verify the identity. The default expected username is `test-manager`; change `expectedUsername` in the environment to the account you are using, or clear it to disable the username assertion.
6. Run the application requests. They inherit the collection-level Bearer token unless explicitly marked `No Auth`.

### PKCE note
The collection selects **Authorization Code (With PKCE)** (`authorization_code_with_pkce`) and uses `S256`. The **Authorize using browser** option is intentionally off; Postman uses the Callback URL stored in the environment (`postmanCallbackUrl`). The Keycloak client must list that exact redirect URI in its Valid Redirect URIs.


Postman generates the PKCE `code_challenge` and `code_verifier` when `challengeAlgorithm` is set to `S256`. Do not add `code_challenge`, `code_challenge_method`, or `code_verifier` manually to the Auth Request Params or Token Request Params. The collection intentionally leaves those manual parameters out.

### URL note

The request URLs intentionally do **not** contain a hard-coded `https://` or `http://` prefix. The selected environment variables already contain the complete base URLs. For example:

- Correct: `{{mainApiBaseUrl}}/api/tournaments`
- Incorrect: `https://{{mainApiBaseUrl}}/api/tournaments`

Do not put a second protocol in front of a base URL variable.

## Working with requests

### Keycloak

- `GET .../.well-known/openid-configuration` — public OIDC discovery document.
- `GET .../protocol/openid-connect/userinfo` — confirms the account represented by the access token.

### Main API

- `GET /api/tournaments` — list tournaments.
- `GET /api/tournaments/{tournamentId}` — get tournament details.
- `POST /api/tournaments` — create a tournament. Its pre-request script generates a unique name and future dates automatically: registration deadline at UTC+7 days, start date at UTC+10 days, and end date at UTC+12 days. On a successful `200 OK` or `201 Created`, the test script attempts to save the returned ID to `tournamentId` and `createdTournamentId`.
- `POST /api/tournaments/{tournamentId}/registration/open` — open registration.

The environment starts with an empty `tournamentId`. Create a tournament first, or set this variable manually to an existing local tournament ID before calling details, registration, or chat requests.

### ChatService

- `GET /api/tournaments/{tournamentId}/messages` — get a message page. `limit={{pageSize}}` is enabled by default (50).
- `GET /api/tournaments/{tournamentId}/messages/after` — get messages after a cursor.

The history request stores cursor values from the response. To request an older page, enable both `beforeSentAtUtc` and `beforeId` on **Get chat messages (page)**. To request messages after the last known message, enable both `afterSentAtUtc` and `afterId` on **Get chat messages after cursor**. Never enable only one part of a cursor pair.

### Development OpenAPI

- Main API: `GET /openapi/v1.json`.
- ChatService: `GET /openapi/v1.json`.

These endpoints are available only when the corresponding service is running in Development and OpenAPI is mapped.

## Not represented as ordinary REST requests

- SignalR Hub endpoint `/hubs/chat` and Hub methods `JoinTournament`, `LeaveTournament`, and `SendMessage` use the SignalR protocol. Use `SportTournaments.ChatClient` to exercise them; a plain HTTP request is not equivalent to a Hub invocation.
- gRPC `TournamentService` calls are internal ChatService → Main API service-to-service calls protected by the service-account policy. They are not public REST operations and should not be called with the user token.
- There are currently no documented HTTP operations in this collection for creating teams, assigning managers, or creating/cancelling tournament registrations.

## Security and source control

These two files are intended to be safe to commit as development templates. They contain localhost URLs, a public OAuth client ID, the realm name, and a non-secret expected test username. They do **not** contain a Keycloak client secret, user password, access token, refresh token, or service-account credential.

Never add credentials or live tokens to the collection or environment. Do not commit a separately exported personal Postman environment if it contains secrets or private values. The `sports-tournament-web` client is a public client using PKCE; do not add a client secret to it.

## Troubleshooting

- **401 from Main API / ChatService:** get a new user access token using `sports-tournament-web`, click **Use Token**, and verify the intended account with UserInfo. Do not use the `sports-tournament-chat-service` client; it produces a service-account token.
- **403 from ChatService:** the token may be valid while the user is not authorized to access that tournament.
- **TLS error from a local HTTPS API:** confirm the local development certificate is trusted and the port is correct. Do not disable certificate validation as a normal workaround.
- **OpenAPI 404:** confirm the service is running in Development and OpenAPI is mapped in the current branch.
- **Cursor query returns 400:** enable both cursor query parameters as a pair and ensure the ID is a valid MongoDB ObjectId.
