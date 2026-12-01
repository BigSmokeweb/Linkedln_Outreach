# Portable Windows release

Release downloads: https://github.com/BigSmokeweb/Linkedln_Outreach/releases (repository access required)

Recipients download the Windows x64 ZIP, extract it, and double-click `Start Lead Desk.cmd`. The private Microsoft runtime is bundled; Node.js, the .NET SDK/runtime, Git and an installer are not needed. The launcher opens the browser only after the app has started. The portable edition uses SQLite; the optional MySQL server provider is excluded from this distribution. Dependency and runtime notices are included.

The portable marker selects the packaged content root, desktop settings, per-Windows-user `%LOCALAPPDATA%\NoLegalPaisa\LeadDesk` storage and loopback-only HTTP/HTTPS ports (5080/7443). It never loads the publisher's existing databases or configuration. Default server/cloud behavior is unchanged without the marker or explicit desktop mode.

Gemini keys may be configured through HTTP only in the explicitly enabled, unproxied loopback owner console. They are encrypted in its local database and never placed in HTTP cookies. Requests outside that exact console retain the HTTPS requirement and normal authorization/CSRF checks. People are imported using bulk paste, screenshots, CSV or manual entry. LinkedIn account sign-in is optional for local imports.

LinkedIn developer-app OAuth still requires HTTPS. A unique localhost certificate is generated in the recipient's private data folder. The app never installs or trusts it. `Open Local Certificate.cmd` opens its public certificate for the user to inspect and, if desired, explicitly trust in Current User. `Open Secure Settings.cmd` opens the HTTPS setup. The guide explains the exact callback and certificate steps. Testing the TLS handshake without certificate validation does not establish browser trust; no root trust was installed during release verification.

`Stop Lead Desk.cmd` validates the recorded PID, start time, executable path and installation directory before stopping its own server. It leaves data intact. It does not stop another Lead Desk installation or an unrelated process with a reused PID.

## Build

From the repository root with the .NET 10 SDK under the workspace `.tools/dotnet` and frontend dependencies installed:

```powershell
./scripts/Build-PortableRelease.ps1 -Version 1.0.4
```

The build publishes a SQLite-only backend, compiles the frontend, bundles installed Microsoft.NETCore.App and Microsoft.AspNetCore.App runtimes with hostfxr/dotnet.exe, packages the setup guide, generates third-party notices, strips local settings/debug symbols, rejects private data/certificate/key files, and creates a ZIP plus SHA256SUMS under `artifacts/releases/v<VERSION>`. Existing staging directories are rejected instead of silently overwritten. No machine-specific secrets are embedded. Publishing a runtime update requires rebuilding the package; bundled runtimes do not depend on the recipient's SDK.

Publish only the reviewed ZIP, checksum and guide to the main Linkedln_Outreach repository. Keep application source history in its existing private repository. Never upload a used data folder, test workspace, certificate private key or developer configuration.

## Verification

The final ZIP was extracted to a separate path and run using only its bundled runtime, with no SDK on PATH. Tests confirmed an empty workspace, 65 services, HTML and HTTP/HTTPS health, lead save/read, CSV export, the exact local OAuth callback and the guarded stop command. Tests used alternate ports and an isolated data directory so the owner's local/public workspaces were untouched. No certificate was trusted automatically. Connection and cross-account API tests, including the portable loopback-only Gemini exception, pass with mocked providers. Real user integrations require their own keys/app setup.

Run `scripts/Verify-PortableRelease.ps1 -Version 1.0.4` in PowerShell 7 to repeat the extracted-package checks. The first verified desktop LinkedIn identity adopts the existing local workspace, preserving leads, Gemini keys and capture pairing; other identities remain isolated. This adoption is limited to explicit desktop mode and an unproxied loopback request.
