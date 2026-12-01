import type { Context } from "./App";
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
          <p>Connect the tools for your private workspace.</p>
        </div>
      </div>
      <PersonalConnections ctx={ctx} />
    </>
  );
}
