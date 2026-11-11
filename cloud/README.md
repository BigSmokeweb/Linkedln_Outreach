# NoLegalPaisa Lead Desk — shareable cloud edition

This standalone edition runs on a Cloudflare Worker with durable D1 storage. It does not proxy the local .NET app and does not contain or copy the owner's API keys, access tokens or lead database.

Visitors add their own LinkedIn developer Client ID and Client Secret, register the exact callback shown in the form, enable the developer app's OpenID Connect product, then sign in with LinkedIn. Each verified developer-app/subject pair owns a separate workspace. Returning with the same pair reopens that workspace on another device. New workspaces are empty apart from the 65-service catalogue.

In Settings, add a personal Gemini key and pair the downloadable extension. Install the cloud extension ZIP from this site: its explicit optional host permission includes this permanent address. The older local-only extension needs this update and a new pairing to use the cloud site. Captures stay in the workspace that paired the extension. Nothing sends LinkedIn messages or crawls further result pages.

Workspace data and encrypted Gemini keys persist in D1. Client-app credentials are encrypted in HttpOnly, Secure, SameSite=Lax cookies for up to 30 days, and cleared on sign-out. OAuth state binds app credentials and the exact origin for ten minutes. Session credentials are random opaque values; only hashes are stored. Sign-out deletes the server session. LinkedIn access tokens are used for identity verification and discarded, not stored or exposed. All lead/search/export/outreach queries include the authenticated workspace; unique active contact indexes and version checks enforce duplicate/concurrency handling.

Runtime configuration is stored in Sites: `PUBLIC_ORIGIN` and the secret `ENCRYPTION_KEY` (32 random bytes encoded base64url). Preserve the encryption key across deployments so saved Gemini keys remain readable. Neither value is read from caller-supplied forwarding headers. The D1 binding is `DB`; schema migrations live in `drizzle` and are applied by Sites, never at request time.

From the repository root, run `npm --prefix client ci`, `npm --prefix cloud run build`, then `npm --prefix cloud test` with Node supporting `node:sqlite`. The cloud build reuses the existing React frontend and updated extension. The standalone Sites checkout is `E:/NLP/lead-desk-shareable`; publish edits from that checkout through the Sites workflow and keep this backend mirror in sync. The tests use a disposable in-memory SQL database and mocked LinkedIn/Gemini providers, including cross-account IDs, forged state, app switching, secret isolation, session replay after logout, duplicate/concurrency checks and extension pairing scope. Multiple real LinkedIn developer apps have not been used in the automated suite.

The build embeds the compiled existing React frontend, catalogue and extension download into a standalone Worker module. Publish through the Sites source/version workflow. D1 and Worker usage are subject to the hosting service's limits. Availability depends on the hosting service; the owner's computer is not required.

The original Windows/.NET app remains separate, with its existing data and integrations preserved. Moving records between editions requires an explicit export/import by their owner.

Published URL: https://nolegalpaisa-lead-desk.unstopabletoxic.chatgpt.site
