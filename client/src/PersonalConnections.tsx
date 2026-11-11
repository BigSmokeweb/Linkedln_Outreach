import { useEffect, useState } from "react";
import { CheckCircle2, Linkedin, Sparkles } from "lucide-react";
import type { Context } from "./App";
import { api, del, post } from "./lib";
import { Badge, Button, External, Field } from "./components";
import LinkedInAppSetup from "./LinkedInAppSetup";

type PersonalStatus = {
  geminiConfigured: boolean;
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
  const [desktop, setDesktop] = useState<{
    enabled: boolean;
    secureUrl: string;
  } | null>(null);
  const load = () =>
    api<PersonalStatus>("/personal/connections").then(setStatus);
  useEffect(() => {
    load().catch((e) => setError(e.message));
    if (!ctx.publicShare)
      api("/desktop/status")
        .then(setDesktop)
        .catch(() => {});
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
      {desktop?.enabled && location.protocol === "http:" && (
        <div className="info-box">
          <span>
            Gemini and browser capture work here. For LinkedIn account sign-in,
            open{" "}
            <a href={desktop.secureUrl + "/#settings"}>secure local settings</a>{" "}
            after completing the certificate steps in QUICKSTART.html.
          </span>
        </div>
      )}
      <p className="personal-connections-note">
        Your leads and connections belong to your private workspace.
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
                  ? "Your workspace key stays hidden. Paste a new key to replace it."
                  : "Saved encrypted for your workspace and available on your other signed-in devices."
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
                      "Your Gemini key was removed from your workspace.",
                    )
                  }
                >
                  Remove my key
                </Button>
              )}
            </div>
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
                  <small>Signed in to your private workspace</small>
                </div>
              </div>
            )}
            <LinkedInAppSetup
              onReady={() => {
                void load().catch((e) => setError(e.message));
              }}
            />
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
                      "Signed out of your private workspace.",
                    )
                  }
                >
                  Disconnect mine
                </Button>
              )}
            </div>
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
