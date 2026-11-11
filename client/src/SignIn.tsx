import { useState } from "react";
import { Linkedin, ShieldCheck } from "lucide-react";
import { post } from "./lib";
import { Button } from "./components";
import LinkedInAppSetup from "./LinkedInAppSetup";

export default function SignIn({ ready }: { ready: boolean }) {
  const [appReady, setAppReady] = useState(ready);
  const [busy, setBusy] = useState(false),
    [error, setError] = useState("");
  async function signIn() {
    setBusy(true);
    setError("");
    try {
      const result = await post<{ url: string }>("/personal/linkedin/start");
      window.location.assign(result.url);
    } catch (e: any) {
      setError(e.message);
      setBusy(false);
    }
  }
  return (
    <main className="signin-page">
      <section className="signin-card">
        <div className="brand-mark">
          N<span>p</span>
        </div>
        <p className="eyebrow">NOLEGALPAISA · LEAD DESK</p>
        <h1>Your own lead desk.</h1>
        <p>
          Sign in with LinkedIn to open your private workspace. Your leads,
          searches and messages stay with your account.
        </p>
        <LinkedInAppSetup onReady={setAppReady} />
        <Button busy={busy} disabled={!appReady} onClick={signIn}>
          <Linkedin size={18} />
          Continue with LinkedIn
        </Button>
        {error && (
          <div className="error-box" role="alert">
            {error}
          </div>
        )}
        {!appReady && (
          <p className="signin-help">
            Save your own developer app above, then continue to LinkedIn.
          </p>
        )}
        <small>
          <ShieldCheck size={15} />
          New accounts start with an empty pipeline. Return using the same
          LinkedIn account and developer app.
        </small>
      </section>
    </main>
  );
}
