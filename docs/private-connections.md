# Private account workspaces

Visitors first add their own LinkedIn developer application's Client ID and Client Secret on the sign-in page, then select **Continue with LinkedIn**. The verified combination of developer app and LinkedIn subject selects the workspace; names, email addresses, URL parameters and lead IDs cannot select another person's data. Returning with the same LinkedIn account and developer app opens the same workspace, including on another device. A different developer app creates a separate workspace. New accounts start with the service catalogue and an empty pipeline.

In Settings, paste a Gemini API key and select **Connect Gemini**. A small provider request validates the key before replacement. The key is encrypted in that account's database, persists across devices, and is never returned to browser JavaScript. New accounts do not inherit the owner's Gemini key. Removing a key affects only that workspace.

LinkedIn identity, developer-app setup and OAuth state use encrypted, HttpOnly, Secure, SameSite=Lax cookies. The Client Secret is never returned in JSON or stored in JavaScript storage. App setup is remembered in that browser for up to 30 days; re-enter it on another device or after signing out. OAuth state binds the exact app credentials for ten minutes, and changing or losing app setup invalidates the pending flow. Credentials are first verified by LinkedIn during the OAuth exchange; saving the form alone does not establish an identity. Sessions expire within 30 days. Signing out clears the cookies and revokes that session on the server; a copied old identity cookie cannot reopen it. Other sessions and saved data remain intact. LinkedIn identity permissions do not grant profile search or messaging access.

Each account can generate its own extension pairing code in Settings. Capture goes only to the workspace that paired the extension. Bulk capture needs no Gemini key; selected-text analysis uses that workspace's key. Pairing or revoking one account does not change another account's credential. The original owner's existing extension pairing continues to work.

## LinkedIn app setup

Each visitor uses their own developer application. In LinkedIn Developers, create the application, enable **Sign In with LinkedIn using OpenID Connect**, and register the exact callback shown on the Lead Desk sign-in page under **Auth → Authorized redirect URLs**. Copy that app's Client ID and Client Secret into Lead Desk, confirm the callback/product setup, save, and continue to LinkedIn. Secrets should be entered only in the app's password field, never in chat or source control. A new hostname requires registering the new callback in each developer app. Once permanent hosting is configured, the callback can stay fixed.

Public visitors cannot fall back to the owner's developer credentials. The unproxied loopback owner console retains its existing advanced OAuth setup and original callback for recovery. Existing protected sessions, owner data, Gemini keys and extension credentials remain usable.

The gateway strips unrelated authentication headers/cookies, forwards only bounded personal connection cookies, overwrites its public-origin marker, and blocks global owner administration. Anonymous public visitors receive no pipeline, export, search, integration or usage data.

## Storage and owner continuity

The original owner is matched only against the original developer app ID and verified subject already stored with the root LinkedIn connection. An identical subject from another developer app cannot claim that workspace. The owner keeps the original root database, leads, settings and integration credentials. Other identities use separate SQLite databases under `DataDirectory/workspaces/<hashed-app-and-subject>/workspace.db`; no owner records or secrets are copied. The original local and public-server root databases remain separate.

Back up the root database, the entire `workspaces` directory and `keys` directory together. The server operator is trusted to administer this storage. The unproxied loopback owner console remains available for setup/recovery. Never expose its backend port directly: public traffic must pass through the gateway, which always applies the public-origin marker. The shipped servers bind to loopback.

## Validation

`tests/workspace-checks` verifies owner continuity, separate databases, returning identities, email collisions, secret isolation, forged/expired sessions, account-bound extension credentials and legacy owner pairings. Its cookie-fixture mode accepts only disposable `artifacts/api-test-*` key directories; it cannot mint sessions using live application keys.

`tests/connections-checks` validates encrypted key storage, failed replacement preservation and OAuth handling with mocked providers. `scripts/api-tests.mjs` adds HTTP checks for anonymous denial, separate identities, guessed record IDs, ownership, exports, searches, capture isolation and logout/replayed cookies. These identities are test fixtures, not multiple real LinkedIn accounts.

Build both check projects with the .NET 10 SDK, then run their DLLs. Run `node scripts/api-tests.mjs`, `node --test scripts/share-server.test.mjs`, and the frontend test/build scripts. For a separate build output, set `LEAD_DESK_TEST_DLL` and `LEAD_DESK_WORKSPACE_FIXTURES` to the corresponding DLL paths before API tests. A real LinkedIn sign-in requires an active registered public host and user consent.
