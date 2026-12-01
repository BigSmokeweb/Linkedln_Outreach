# Lead Desk — LinkedIn Outreach

**Live Demo (GitHub Pages):** <https://bigsmokeweb.github.io/Linkedln_Outreach/>

Lead Desk is a private lead pipeline for LinkedIn outreach, built for [NoLegalPaisa](https://nolegalpaisa.com). It helps you find people who may need a service, capture them into a reviewable pipeline, and prepare personalised outreach drafts. **You review everything and send messages yourself — Lead Desk never sends a message or crawls LinkedIn for you.**

## Features

- **Service-aware discovery** — a catalogue of 62 NoLegalPaisa services (`server/service-catalog.json`). Pick a service and Lead Desk fills editable search criteria (roles, keywords, cities) and builds LinkedIn People search links. An optional AI helper turns a plain-English description into a search.
- **One-click browser capture** — a Chrome/Edge extension adds every person on the LinkedIn People results page you already have open, or analyses selected profile or post text. Bulk capture needs no AI key.
- **Lead pipeline** — stages `New → Qualified → Contacted → Replied → Meeting → Won / Lost`, buying signals, evidence and notes, duplicate detection, a fit score built from verification checks (identity, role, company, contact, signal), trash/restore, and optimistic-concurrency version checks.
- **Import and export** — CSV import (up to 500 rows per batch, with preview) and CSV export that neutralises spreadsheet formula injection.
- **AI-drafted outreach** — Gemini drafts a LinkedIn invite (max 200 characters), LinkedIn message or email from the captured profile text. Drafts are labelled as unverified; a search match is not treated as proof of buying intent.
- **Guard rails** — leads must be approved before outreach can be logged, "Do not contact" blocks drafting and logging, and LinkedIn invites have a configurable daily limit (default 15). Daily AI usage is capped too (default 50).
- **Private workspaces** — each LinkedIn developer app + verified LinkedIn identity gets its own isolated workspace. Gemini keys are encrypted at rest and never returned to browser JavaScript.

## Editions

| Edition | What it is | Storage |
| --- | --- | --- |
| **GitHub Pages (Static Demo)** (`.github/workflows/pages.yml`) | Static React app hosted at <https://bigsmokeweb.github.io/Linkedln_Outreach/> | Browser `localStorage` |
| **Local server** (`server/` + `client/`) | ASP.NET (.NET 10) API serving a React app | SQLite by default, MySQL optional |
| **Portable Windows release** | Self-contained ZIP with the runtime bundled — extract and double-click `Start Lead Desk.cmd`. Downloads: [LeadDesk-Portable releases](https://github.com/BigSmokeweb/LeadDesk-Portable/releases) | SQLite in `%LOCALAPPDATA%\NoLegalPaisa\LeadDesk` |
| **Cloud edition** (`cloud/`) | Standalone Cloudflare Worker with D1 storage | D1 |

The editions are separate; moving records between them is an explicit CSV export and import.

## Repository layout

```
client/      React 19 + TypeScript + Vite frontend (Vitest tests)
server/      ASP.NET minimal-API backend (EF Core, SQLite/MySQL, Gemini integration)
extension/   Lead Desk Capture — Manifest V3 browser extension
cloud/       Cloudflare Worker + D1 edition (migrations in cloud/drizzle)
release/     Windows launcher scripts and quick-start guide for the portable ZIP
scripts/     PowerShell and Node helpers: setup, start, release build, API tests
tests/       .NET check projects and fixtures
docs/        Portable release, private connections and service catalogue notes
```

## Quick start (local, Windows)

Requirements: **.NET 10 SDK** and **Node.js** (the Docker build uses Node 24). If no .NET 10 SDK is found, `scripts/Setup.ps1` downloads one into `.tools/`.

```powershell
./scripts/Setup.ps1          # installs a local .NET SDK if needed, then builds and starts
# or, once the SDK is installed:
./scripts/Start-LeadDesk.ps1
```

Open <http://127.0.0.1:5080>. Data is preserved between runs. Use `-NoBuild` to skip rebuilding and `-Https` to also serve `https://localhost:7443`, which LinkedIn OAuth requires.

### Manual run (any OS)

```bash
npm --prefix client ci
npm --prefix client run build        # outputs client/dist, which the server serves
cd server && dotnet run --urls http://127.0.0.1:5080
```

For frontend development, run `npm --prefix client run dev` (Vite on `127.0.0.1:5173`) alongside the server in the Development environment.

### Docker Compose (MySQL)

```bash
cp .env.example .env     # set two different long random passwords
docker compose up --build
```

The app listens on `127.0.0.1:5080` only, backed by MySQL 8.4. Alternatively, copy `server/appsettings.Local.example.json` to `server/appsettings.Local.json` (git-ignored) to point the local server at your own MySQL.

## Configuration

Settings are read from `server/appsettings.json`, an optional `server/appsettings.Local.json`, environment variables and command-line arguments.

| Setting | Default | Notes |
| --- | --- | --- |
| `Urls` | `http://127.0.0.1:5080` | Kestrel bind address |
| `Database:Provider` | `Sqlite` | `Sqlite` or `MySql` |
| `Database:ConnectionString` | `Data Source=.data/leaddesk.db` | |
| `DataDirectory` | `.data` | Holds data-protection keys and per-account workspace databases |
| `AllowedHosts` | `localhost;127.0.0.1` | Add your hostname if you host it |
| `Gemini:Model` | `gemini-3.1-flash-lite` | Overridable in Settings |

Day-to-day options (sender name, invite limit, target cities, retention days, AI daily limit) live in the in-app **Settings** page.

## Connecting your accounts

1. **Gemini** — open Settings, paste your own Gemini API key and choose **Connect Gemini**. The key is validated, encrypted and kept per workspace.
2. **LinkedIn sign-in (optional for local capture)** — create a LinkedIn developer app, enable **Sign In with LinkedIn using OpenID Connect**, register the exact callback URL shown on the sign-in page, then enter the app's Client ID and Client Secret in Lead Desk. See [docs/private-connections.md](docs/private-connections.md).
3. **Browser extension** — in `chrome://extensions` (or `edge://extensions`) enable Developer mode, choose **Load unpacked**, and select the `extension/` folder (Chrome 120+). In Settings → Browser capture generate a pairing code, then enter the server address and code in the extension's setup. Open a LinkedIn People search and click the extension icon to add the displayed results, or select text on a profile or post first to analyse it.

## Testing

```bash
npm --prefix client test                      # frontend (Vitest)
node --test extension/*.test.mjs              # extension
node --test scripts/*.test.mjs                # showcase and share-gateway scripts
npm --prefix cloud test                       # cloud edition (needs Node with node:sqlite)
dotnet run --project tests/capture-checks     # capture rules
dotnet run --project tests/connections-checks # encrypted keys and OAuth, mocked providers
dotnet run --project tests/workspace-checks   # workspace isolation and owner continuity
node scripts/api-tests.mjs                    # HTTP-level isolation tests
```

`scripts/api-tests.mjs` expects the built check DLLs; set `LEAD_DESK_TEST_DLL` and `LEAD_DESK_WORKSPACE_FIXTURES` to use a separate build output. All provider calls in the automated suites are mocked, and no real LinkedIn or Gemini credentials are needed.

## Building the portable Windows release

With the .NET 10 SDK and frontend dependencies installed:

```powershell
./scripts/Build-PortableRelease.ps1 -Version 1.0.1
./scripts/Verify-PortableRelease.ps1 -Version 1.0.1   # PowerShell 7
```

The ZIP and `SHA256SUMS` are written to `artifacts/releases/v<VERSION>`. Details are in [docs/portable-release.md](docs/portable-release.md).

## Security and privacy notes

- The server binds to loopback only; never expose its port directly. For public sharing, traffic must go through the restricted gateway in `scripts/share-server.mjs`, which allow-lists routes and strips unrelated cookies and headers.
- State-changing API calls require a custom header and same-origin checks; the server sets a strict Content-Security-Policy.
- Secrets (Gemini keys, app credentials) are encrypted with ASP.NET Data Protection; the `keys/` folder must be backed up together with the databases.
- `.env`, `appsettings.Local.json`, databases and the `.data/` folder are git-ignored. Never commit them or upload a used data folder.
- Captured LinkedIn details are unverified and should be reviewed before use. Use Lead Desk in line with LinkedIn's terms and applicable data-protection law, and honour opt-outs via "Do not contact".

## Further reading

- [docs/service-catalog.md](docs/service-catalog.md) — how the service catalogue was built
- [docs/private-connections.md](docs/private-connections.md) — workspaces, OAuth and key storage
- [docs/portable-release.md](docs/portable-release.md) — portable build and verification
- [cloud/README.md](cloud/README.md) — the Cloudflare Worker edition

## License

No license file is included in this repository yet. Add one before accepting contributions or redistributing.
