# Private browser connections

Settings now offers each visitor a Gemini key field and a LinkedIn connection button. The app remains open without an application login; the lead pipeline remains shared.

## Visitor flow

1. Create a Gemini API key in [Google AI Studio](https://aistudio.google.com/apikey), paste it into Settings and select **Connect Gemini**. The app validates it with a small provider request before saving it. An invalid replacement leaves the previous key intact.
2. Select **Connect LinkedIn**, sign in on LinkedIn and approve `openid profile email`. This confirms the visitor's identity. People capture continues through the browser extension; the app does not gain arbitrary profile search or messaging permissions.
3. **Remove my key** and **Disconnect mine** clear only this browser's private connection. They do not remove the workspace owner's stored credentials or account.

Credentials are kept in authenticated, encrypted `HttpOnly`, `Secure`, `SameSite=Lax` cookies on the current app origin, for up to 30 days. API keys and access tokens are never returned in JSON, placed in browser JavaScript storage, included in URLs or stored in shared settings. The server decrypts a cookie only to perform the requested provider operation. Clearing browser cookies or changing the temporary hostname requires reconnecting.

Web-app Gemini requests use the browser's personal key when one is connected; otherwise the existing workspace key remains available. Workspace request limits still apply. Bulk extension capture needs no AI key. Existing selected-text extension requests use the workspace integration because extension requests do not carry the website's private cookies.

## One-time LinkedIn app owner setup for an address

Visitors reuse the owner's existing LinkedIn developer application. They do not need their own developer app or Client Secret.

1. Enable **Sign In with LinkedIn using OpenID Connect** in the developer application.
2. Under **Auth → Authorized redirect URLs**, add the exact address shown in the website's owner-setup instructions: `https://PUBLIC-HOST/auth/personal/linkedin/callback`. Keep the existing local callback.
3. In the showcase owner controls at `http://127.0.0.1:5084/#settings`, expand **Workspace connections and browser extension** and save that same address in **Visitor LinkedIn callback URL**. The Client ID and Client Secret stay in the existing owner-only setup. The original local workspace has separate settings.

The public button remains unavailable until the callback setting matches the current origin. Temporary tunnel hostname changes require registering and enabling the new callback. The gateway exposes only the personal OAuth callback; the original owner OAuth route and settings APIs remain blocked publicly.

## Isolation and validation

The gateway forwards only `LeadDesk.Personal.*` connection cookies (including bounded cookie chunks), strips other cookies and Authorization headers, and sets its own validated public-origin header. Only personal Set-Cookie headers are relayed. The backend validates OAuth state, expiry, origin and exact callback before exchanging a code, and uses separate encryption purposes for keys, accounts and OAuth state.

`tests/connections-checks` covers separate browsers, encrypted/chunked cookies, tampering, expiry, provider-key selection, failed replacements, OAuth scopes/state/callbacks and preservation of owner credentials, using mocked providers with no external API calls. Gateway and API checks exercise route restrictions, cookie forwarding and invalid input. A real LinkedIn sign-in also requires the developer-portal callback registration and user consent.
