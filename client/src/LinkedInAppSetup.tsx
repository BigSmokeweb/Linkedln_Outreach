import { useEffect, useState } from "react";
import { Copy, CheckCircle2 } from "lucide-react";
import { api, post } from "./lib";
import { Button, External, Field } from "./components";

type AppSetup = { configured: boolean; clientId: string; callback: string };
export default function LinkedInAppSetup({
  onReady,
}: {
  onReady: (ready: boolean) => void;
}) {
  const [setup, setSetup] = useState<AppSetup | null>(null);
  const [clientId, setClientId] = useState("");
  const [secret, setSecret] = useState("");
  const [registered, setRegistered] = useState(false);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState("");
  const [copied, setCopied] = useState(false);
  const [editing, setEditing] = useState(false);
  async function load() {
    const value = await api<AppSetup>("/personal/linkedin/app");
    setSetup(value);
    setClientId(value.clientId);
    setRegistered(value.configured);
    onReady(value.configured);
  }
  useEffect(() => {
    load().catch((e) => setError(e.message));
  }, []);
  async function save(e: React.FormEvent) {
    e.preventDefault();
    setBusy(true);
    setError("");
    try {
      await post("/personal/linkedin/app", {
        clientId: clientId.trim(),
        clientSecret: secret.trim(),
      });
      setSecret("");
      await load();
      setEditing(false);
    } catch (e: any) {
      setError(e.message);
    } finally {
      setBusy(false);
    }
  }
  return (
    <section className="linkedin-app-setup">
      <h2>Your LinkedIn developer app</h2>
      <p>
        Use your own Client ID and Client Secret. Each person sets up their own
        app once in this browser.
      </p>
      {setup?.configured && !editing ? (
        <div className="own-app-summary">
          <span>
            <CheckCircle2 size={17} /> App saved · {setup.clientId}
          </span>
          <Button variant="ghost" onClick={() => setEditing(true)}>
            Change app
          </Button>
        </div>
      ) : (
        <>
          <ol>
            <li>
              Open{" "}
              <External href="https://www.linkedin.com/developers/apps">
                LinkedIn Developers
              </External>
              , create your app, and enable{" "}
              <strong>Sign In with LinkedIn using OpenID Connect</strong> in
              Products.
            </li>
            <li>
              Under <strong>Auth → Authorized redirect URLs</strong>, add this
              exact callback:
            </li>
          </ol>
          <div className="own-app-callback">
            <input
              aria-label="Your LinkedIn callback URL"
              readOnly
              value={setup?.callback || "Open this website using HTTPS."}
            />
            <Button
              variant="ghost"
              disabled={!setup?.callback}
              onClick={() =>
                navigator.clipboard
                  .writeText(setup!.callback)
                  .then(() => setCopied(true))
                  .catch(() => setError("Select and copy the callback above."))
              }
            >
              <Copy size={15} /> {copied ? "Copied" : "Copy"}
            </Button>
          </div>
          <form onSubmit={save}>
            <Field label="Your LinkedIn Client ID">
              <input
                value={clientId}
                onChange={(e) => {
                  setClientId(e.target.value);
                  setRegistered(false);
                }}
                autoComplete="off"
                maxLength={100}
                required
              />
            </Field>
            <Field
              label="Your LinkedIn Client Secret"
              hint={
                setup?.configured && setup.clientId === clientId.trim()
                  ? "Leave blank to keep your saved secret."
                  : "Encrypted and hidden after saving. Enter it here, never in chat."
              }
            >
              <input
                type="password"
                value={secret}
                onChange={(e) => setSecret(e.target.value)}
                autoComplete="new-password"
                maxLength={200}
                required={
                  !setup?.configured || setup.clientId !== clientId.trim()
                }
              />
            </Field>
            <label className="own-app-confirm">
              <input
                type="checkbox"
                checked={registered}
                onChange={(e) => setRegistered(e.target.checked)}
              />{" "}
              I enabled OpenID Connect and registered the callback above in my
              app.
            </label>
            <Button
              type="submit"
              busy={busy}
              disabled={!setup?.callback || !registered || !clientId.trim()}
            >
              Save my LinkedIn app
            </Button>
          </form>
        </>
      )}
      {error && (
        <div className="error-box" role="alert">
          {error}
        </div>
      )}
      <small>
        Your app secret stays encrypted in an HttpOnly browser cookie for up to
        30 days and is cleared on sign-out. Use the same developer app on other
        devices to return to this workspace.
      </small>
    </section>
  );
}
