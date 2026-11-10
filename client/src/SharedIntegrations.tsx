import { Download, MousePointerClick } from "lucide-react";
import type { Context } from "./App";
import { Badge } from "./components";
import PersonalConnections from "./PersonalConnections";

export default function SharedIntegrations({ ctx }: { ctx: Context }) {
  return (
    <>
      <div className="page-heading">
        <div>
          <div className="eyebrow">YOUR TOOLS</div>
          <h1>
            Integrations<span className="heading-dot">.</span>
          </h1>
          <p>Connected services for discovery, capture and outreach drafts.</p>
        </div>
      </div>
      <PersonalConnections ctx={ctx} />
      <div className="integration-overview">
        <section className="panel service-card capture-service">
          <header className="service-card-header">
            <span className="service-symbol capture">
              <MousePointerClick size={24} />
            </span>
            <div>
              <h2>Lead Desk Capture</h2>
              <p>People results to pipeline in one click</p>
            </div>
            <Badge tone="green">Chrome & Edge</Badge>
          </header>
          <div className="service-card-body">
            <ol className="capture-workflow">
              <li>
                <strong>Open People results</strong>
                <span>Run a search in LinkedIn.</span>
              </li>
              <li>
                <strong>Click the LD icon</strong>
                <span>Add the displayed people together.</span>
              </li>
              <li>
                <strong>Review in your pipeline</strong>
                <span>Duplicates are skipped. CSV download is optional.</span>
              </li>
            </ol>
            <div className="service-card-actions">
              <a
                className="button secondary"
                href="/downloads/lead-desk-capture.zip"
                download
              >
                <Download size={16} />
                Download extension
              </a>
              <details className="capture-install">
                <summary>Installation and pairing</summary>
                <p>
                  Extract the ZIP. Open chrome://extensions or
                  edge://extensions, enable Developer mode, choose Load unpacked
                  and select the extracted folder. Enter this app’s URL in
                  extension settings and use a pairing code from the local
                  showcase controls. Existing installations only need Reload;
                  pairing is preserved.
                </p>
                <p>
                  For per-person hover buttons, right-click an empty part of a
                  People results page and choose “Show Lead Desk hover / Add all
                  buttons.”
                </p>
              </details>
            </div>
          </div>
        </section>
      </div>
    </>
  );
}
