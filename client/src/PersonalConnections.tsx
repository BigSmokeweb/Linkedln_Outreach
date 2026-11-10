import { useEffect, useState } from "react";
import { CheckCircle2, Copy, Linkedin, Sparkles } from "lucide-react";
import type { Context } from "./App";
import { api, del, post } from "./lib";
import { Badge, Button, External, Field } from "./components";

type PersonalStatus = {
  geminiConfigured: boolean;
  workspaceGeminiAvailable: boolean;
  linkedin: {
    name: string;
    email: string;
    expiresAt: string;
    expired: boolean;
  } | null;
  linkedinReady: boolean;
  callback: string;
  appConfigured: boolean;
};

export default function PersonalConnections({ ctx }: { ctx: Context }) {
  const [status, setStatus] = useState<PersonalStatus | null>(null);
  const [key, setKey] = useState("");
  const [busy, setBusy] = useState("");
  const [error, setError] = useState("");
  const load = () =>
    api<PersonalStatus>("/personal/connections").then(setStatus);
  useEffect(() => {
    load().catch((e) => setError(e.message));
  }, []);
  async function action(
    kind: string,
    run: () => Promise<unknown>,
    message: string,
  ) {
    setBusy(kind);
    setError("");
    try {
      await run();
      setKey("");
      await load();
      await ctx.refresh();
      ctx.notify(message);
    } catch (e: any) {
      setError(e.message);
    } finally {
      setBusy("");
    }
  }
  async function connectLinkedIn() {
    setBusy("linkedin");
    setError("");
    try {
      const result = await post<{ url: string }>("/personal/linkedin/start");
      window.location.assign(result.url);
    } catch (e: any) {
      setError(e.message);
      setBusy("");
    }
  }
  const linked = status?.linkedin && !status.linkedin.expired;
  return (
    <>
      <p className="personal-connections-note">
        Your connections are private to this browser. The lead pipeline is
        shared.
      </p>
      {error && (
        <div className="error-box" role="alert">
          {error}
        </div>
      )}
      <div className="integration-overview personal-connections">
        <section className="panel service-card">
          <header className="service-card-header">
            <span className="service-symbol gemini">
              <Sparkles size={24} />
            </span>
            <div>
              <h2>Your Gemini key</h2>
              <p>Paste once. Connect and test.</p>
            </div>
            <Badge tone={status?.geminiConfigured ? "green" : "neutral"}>
              {status?.geminiConfigured ? "Connected" : "Not connected"}
            </Badge>
          </header>
          <div className="service-card-body">
            <p>
              Create a key in{" "}
              <External href="https://aistudio.google.com/apikey">
                Google AI Studio
              </External>
              , paste it below, then connect.
            </p>
            <Field
              label="Gemini API key"
              hint={
                status?.geminiConfigured
                  ? "Your saved key stays hidden. Paste a new key to replace it."
                  : "Used for your AI requests in this browser."
              }
            >
              <input
                type="password"
                value={key}
                onChange={(e) => setKey(e.target.value)}
                placeholder="Paste your Gemini API key"
                autoComplete="new-password"
                spellCheck={false}
                maxLength={200}
              />
            </Field>
            <div className="actions">
              <Button
                busy={busy === "gemini"}
                disabled={!key.trim() || !!busy || !status}
                onClick={() =>
                  action(
                    "gemini",
                    () => post("/personal/gemini", { key: key.trim() }),
                    "Your Gemini key is connected and tested.",
                  )
                }
              >
                <CheckCircle2 size={16} />
                Connect Gemini
              </Button>
              {status?.geminiConfigured && (
                <Button
                  variant="ghost"
                  disabled={!!busy}
                  onClick={() =>
                    action(
                      "remove-gemini",
                      () => del("/personal/gemini"),
                      "Your Gemini key was removed from this browser.",
                    )
                  }
                >
                  Remove my key
                </Button>
              )}
            </div>
            {!status?.geminiConfigured && status?.workspaceGeminiAvailable && (
              <small className="personal-fallback">
                Workspace Gemini is available until you connect your own key.
              </small>
            )}
          </div>
        </section>
        <section className="panel service-card">
          <header className="service-card-header">
            <span className="service-symbol linkedin">
              <Linkedin size={24} />
            </span>
            <div>
              <h2>Your LinkedIn account</h2>
              <p>Sign in directly with LinkedIn.</p>
            </div>
            <Badge tone={linked ? "green" : "neutral"}>
              {linked
                ? "Connected"
                : status?.linkedin?.expired
                  ? "Reconnect needed"
                  : "Not connected"}
            </Badge>
          </header>
          <div className="service-card-body">
            {status?.linkedin && (
              <div className="service-account">
                <span className="service-account-dot" />
                <div>
                  <strong>{status.linkedin.name}</strong>
                  <small>Connected only in this browser</small>
                </div>
              </div>
            )}
            <p>
              Continue to LinkedIn, choose your account and approve the identity
              permissions. Your LinkedIn password is entered only on LinkedIn.
            </p>
            <div className="actions">
              <Button
                busy={busy === "linkedin"}
                disabled={!status?.linkedinReady || !!busy}
                onClick={connectLinkedIn}
              >
                <Linkedin size={16} />
                {linked ? "Change LinkedIn account" : "Connect LinkedIn"}
              </Button>
              {status?.linkedin && (
                <Button
                  variant="ghost"
                  disabled={!!busy}
                  onClick={() =>
                    action(
                      "remove-linkedin",
                      () => del("/personal/linkedin"),
                      "Your LinkedIn connection was removed from this browser.",
                    )
                  }
                >
                  Disconnect mine
                </Button>
              )}
            </div>
            {status && !status.linkedinReady && (
              <div className="personal-setup-note">
                <strong>One-time owner setup needed</strong>
                <p>
                  The app owner needs to enable LinkedIn sign-in for this
                  website address. Visitors will then connect with one button.
                </p>
                <details>
                  <summary>Owner setup instructions</summary>
                  <ol>
                    <li>
                      In the LinkedIn developer app, enable{" "}
                      <strong>
                        Sign In with LinkedIn using OpenID Connect
                      </strong>
                      .
                    </li>
                    <li>
                      Add the callback below under{" "}
                      <strong>Auth → Authorized redirect URLs</strong>.
                    </li>
                    <li>
                      In the showcase owner controls at 127.0.0.1:5084, open
                      Settings and save this same address as the{" "}
                      <strong>Visitor LinkedIn callback URL</strong>.
                    </li>
                  </ol>
                  <div className="callback-box">
                    <code>
                      {status.callback || "Open this app using HTTPS."}
                    </code>
                    <button
                      className="icon-button"
                      aria-label="Copy visitor callback URL"
                      disabled={!status.callback}
                      onClick={() =>
                        navigator.clipboard
                          .writeText(status.callback)
                          .then(() => ctx.notify("Visitor callback copied."))
                          .catch(() =>
                            ctx.notify(
                              "Select and copy the callback manually.",
                              true,
                            ),
                          )
                      }
                    >
                      <Copy size={15} />
                    </button>
                  </div>
                  <External href="https://www.linkedin.com/developers/apps">
                    Open LinkedIn Developer Portal
                  </External>
                </details>
              </div>
            )}
            <small className="personal-fallback">
              Connects your identity. Capture people with the browser extension;
              review and send messages yourself.
            </small>
          </div>
        </section>
      </div>
    </>
  );
}
