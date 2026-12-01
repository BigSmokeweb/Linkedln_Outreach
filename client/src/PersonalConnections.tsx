import { useEffect, useState } from "react";
import { ArrowRight, CheckCircle2, Linkedin, Sparkles } from "lucide-react";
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
      <section
        className="panel quick-setup-overview"
        aria-label="Workspace setup progress"
      >
        <div>
          <span className="eyebrow">QUICK SETUP</span>
          <h2>Your workspace is ready to use</h2>
          <p>
            Add your tools below, or start with a lead now. You can finish setup
            anytime.
          </p>
        </div>
        <div className="setup-checklist" aria-live="polite">
          <span>
            <CheckCircle2 size={16} /> Private workspace ready
          </span>
          <span className={status?.geminiConfigured ? "complete" : ""}>
            {status?.geminiConfigured ? (
              <CheckCircle2 size={16} />
            ) : (
              <span className="setup-step-number">1</span>
            )}
            {status?.geminiConfigured
              ? "Gemini connected"
              : "Connect Gemini for AI"}
          </span>
        </div>
        <div className="actions">
          <Button onClick={() => ctx.navigate("discover")}>
            Find people <ArrowRight size={16} />
          </Button>
          <Button variant="secondary" onClick={ctx.addLead}>
            Add a lead
          </Button>
        </div>
      </section>
      {error && (
        <div className="error-box" role="alert">
          {error}
          {!status && (
            <Button
              variant="secondary"
              onClick={() => {
                setError("");
                void load().catch((e) => setError(e.message));
              }}
            >
              Try again
            </Button>
          )}
        </div>
      )}
      <div className="quick-setup-connections">
        <section className="panel service-card" id="gemini-setup">
          <header className="service-card-header">
            <span className="service-symbol gemini">
              <Sparkles size={24} />
            </span>
            <div>
              <h2>1 · Connect Gemini</h2>
              <p>For search suggestions and message drafts.</p>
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
            <form
              onSubmit={(event) => {
                event.preventDefault();
                if (key.trim() && !busy && status)
                  void action(
                    "gemini",
                    () => post("/personal/gemini", { key: key.trim() }),
                    "Your Gemini key is connected and tested.",
                  );
              }}
            >
              <Field
                label="Gemini API key"
                hint={
                  status?.geminiConfigured
                    ? "Your workspace key stays hidden. Paste a new key to replace it."
                    : desktop?.enabled
                      ? "Saved privately on this computer. You can also continue without AI."
                      : "Saved encrypted for your private workspace."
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
                  type="submit"
                >
                  <CheckCircle2 size={16} />
                  Connect Gemini
                </Button>
                {status?.geminiConfigured && (
                  <Button
                    variant="ghost"
                    type="button"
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
            </form>
          </div>
        </section>
        <section className="panel service-card">
          <header className="service-card-header">
            <div>
              <h2>Import your people</h2>
              <p>Bulk paste, screenshot, CSV or manual entry.</p>
            </div>
          </header>
          <div className="service-card-body">
            <p>
              Open Find people and choose Import people. Review the details,
              then add selected rows or download a CSV.
            </p>
            <p className="small-note">
              Text and screenshot extraction use Gemini. CSV and manual entry
              work without AI.
            </p>
            <Button onClick={() => ctx.navigate("discover")}>
              Open Find people <ArrowRight size={16} />
            </Button>
          </div>
        </section>
      </div>
      <details className="optional-linkedin-setup">
        <summary>
          Optional · LinkedIn account sign-in {linked ? "· Connected" : ""}
        </summary>
        <p className="muted">
          Use this only to connect your account identity. Copy text or take a
          screenshot from your LinkedIn browser session to import people.
        </p>
        {desktop?.enabled && location.protocol === "http:" ? (
          <div className="info-box">
            <span>
              LinkedIn sign-in needs secure local settings. First review the
              certificate instructions in QUICKSTART.html, then{" "}
              <a href={desktop.secureUrl + "/#settings"}>
                open secure settings
              </a>
              .
            </span>
          </div>
        ) : (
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
                Continue to LinkedIn, choose your account and approve the
                identity permissions. Your LinkedIn password is entered only on
                LinkedIn.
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
                Connects your identity. Import people with pasted text,
                screenshots or CSV; review and send messages yourself.
              </small>
            </div>
          </section>
        )}
      </details>
    </>
  );
}
