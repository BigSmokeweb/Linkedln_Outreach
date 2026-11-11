# Private account workspaces

Visitors select **Continue with LinkedIn** to open their private Lead Desk. A verified LinkedIn subject selects the workspace; names, email addresses, URL parameters and lead IDs cannot select another person's data. Returning with the same LinkedIn account opens the same workspace, including on another device. New accounts start with the service catalogue and an empty pipeline.

In Settings, paste a Gemini API key and select **Connect Gemini**. A small provider request validates the key before replacement. The key is encrypted in that account's database, persists across devices, and is never returned to browser JavaScript. New accounts do not inherit the owner's Gemini key. Removing a key affects only that workspace.

LinkedIn identity and OAuth state use encrypted, HttpOnly, Secure, SameSite=Lax cookies. Sessions expire within 30 days. Signing out clears the cookies and revokes that session on the server; a copied old cookie cannot reopen it. Other sessions and saved data remain intact. LinkedIn identity permissions do not grant profile search or messaging access.

Each account can generate its own extension pairing code in Settings. Capture goes only to the workspace that paired the extension. Bulk capture needs no Gemini key; selected-text analysis uses that workspace's key. Pairing or revoking one account does not change another account's credential. The original owner's existing extension pairing continues to work.

## LinkedIn app setup

Visitors reuse the existing developer application's OpenID Connect product and never need its Client Secret. Register the exact `https://PUBLIC-HOST/auth/personal/linkedin/callback` URL under the app's authorized redirect URLs, then save the identical **Visitor LinkedIn callback URL** in the local owner controls for the public server at `http://127.0.0.1:5084/#settings`. Keep the original local callback. The sign-in button stays unavailable until the registered setting matches the current host. A new temporary tunnel hostname requires updating both places.

The gateway strips unrelated authentication headers/cookies, forwards only bounded personal connection cookies, overwrites its public-origin marker, and blocks global owner administration. Anonymous public visitors receive no pipeline, export, search, integration or usage data.

## Storage and owner continuity

The original owner is matched only against the verified subject already stored with the root LinkedIn connection. That owner keeps the original root database, leads, settings and integration credentials. Other identities use separate SQLite databases under `DataDirectory/workspaces/<hashed-app-and-subject>/workspace.db`; no owner records or secrets are copied. The original local and public-server root databases remain separate.

Back up the root database, the entire `workspaces` directory and `keys` directory together. The server operator is trusted to administer this storage. The unproxied loopback owner console remains available for setup/recovery. Never expose its backend port directly: public traffic must pass through the gateway, which always applies the public-origin marker. The shipped servers bind to loopback.

## Validation

`tests/workspace-checks` verifies owner continuity, separate databases, returning identities, email collisions, secret isolation, forged/expired sessions, account-bound extension credentials and legacy owner pairings. Its cookie-fixture mode accepts only disposable `artifacts/api-test-*` key directories; it cannot mint sessions using live application keys.

`tests/connections-checks` validates encrypted key storage, failed replacement preservation and OAuth handling with mocked providers. `scripts/api-tests.mjs` adds HTTP checks for anonymous denial, separate identities, guessed record IDs, ownership, exports, searches, capture isolation and logout/replayed cookies. These identities are test fixtures, not multiple real LinkedIn accounts.

Build both check projects with the .NET 10 SDK, then run their DLLs. Run `node scripts/api-tests.mjs`, `node --test scripts/share-server.test.mjs`, and the frontend test/build scripts. For a separate build output, set `LEAD_DESK_TEST_DLL` and `LEAD_DESK_WORKSPACE_FIXTURES` to the corresponding DLL paths before API tests. A real LinkedIn sign-in requires an active registered public host and user consent.
