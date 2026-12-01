import Papa from "papaparse";
import type {
  Category,
  Criteria,
  Integration,
  Lead,
  LeadInput,
  Outreach,
  Overview,
  SavedSearch,
  SearchLink,
  Settings,
  Staff,
} from "./types";
import { CHECKS, STAGES } from "./lib";

const STORAGE_KEY = "nolegalpaisa_lead_desk_demo_v1";

interface DemoState {
  staff: Staff[];
  categories: Category[];
  leads: Lead[];
  searches: SavedSearch[];
  outreach: Outreach[];
  settings: Settings;
  geminiKey: string;
}

const nowIso = (offsetHours = 0) =>
  new Date(Date.now() + offsetHours * 3600_000).toISOString();

function makeChecks(verifiedKinds: string[], owner = "Demo Owner") {
  const at = nowIso(-12);
  return CHECKS.map(([kind]) => ({
    id: `${kind}-${Math.random().toString(36).slice(2, 8)}`,
    kind,
    verified: verifiedKinds.includes(kind),
    checkedAt: verifiedKinds.includes(kind) ? at : null,
    checkedBy: verifiedKinds.includes(kind) ? owner : "",
  }));
}

function computeCredibility(checks: { kind: string; verified: boolean }[]) {
  return CHECKS.reduce(
    (sum, [kind, , weight]) =>
      sum + (checks.some((c) => c.kind === kind && c.verified) ? weight : 0),
    0,
  );
}

function computeFit(lead: Pick<LeadInput, "signal" | "title" | "company" | "city" | "evidence">) {
  let score = 35;
  if (lead.signal && lead.signal !== "None") score += 25;
  if (lead.title) score += 15;
  if (lead.company) score += 10;
  if (lead.city) score += 5;
  if (lead.evidence) score += 10;
  return Math.min(100, score);
}

function defaultState(): DemoState {
  const categories: Category[] = [
    {
      id: "dpdp",
      group: "Privacy & Data",
      name: "DPDP & Privacy Compliance",
      audience: "SaaS founders, CTOs, DPOs, Legal Heads",
      signal: "Raised funding",
      titles: "Founder, CTO, VP Engineering, General Counsel, DPO",
      keywords: "DPDP, privacy policy, data protection, consent manager",
      phrases: "DPDP compliance, privacy audit, GDPR to DPDP",
      jobs: "Data Protection Officer, Compliance Manager",
    },
    {
      id: "posh",
      group: "Workplace",
      name: "POSH & Workplace Compliance",
      audience: "HR Heads, People Ops, Founders (10+ employees)",
      signal: "Hiring",
      titles: "Head of HR, People Operations, CHRO, Founder",
      keywords: "POSH, internal committee, workplace policy, HR compliance",
      phrases: "POSH training, IC external member, annual POSH report",
      jobs: "HR Manager, People Partner",
    },
    {
      id: "incorporation",
      group: "Startup Legal",
      name: "Startup Incorporation & ROC",
      audience: "Early-stage founders, accelerators, CFOs",
      signal: "New company",
      titles: "Co-Founder, CEO, Finance Lead",
      keywords: "incorporation, MCA, ROC filing, SHA, founders agreement",
      phrases: "registering pvt ltd, cap table cleanup, angel round",
      jobs: "Company Secretary, Finance Controller",
    },
    {
      id: "trademark",
      group: "Brand & IP",
      name: "Trademark & IP Protection",
      audience: "D2C brands, SaaS products, marketing leads",
      signal: "Posted on topic",
      titles: "Founder, Brand Manager, Marketing Head",
      keywords: "trademark, brand name, copyright, IP infringement",
      phrases: "trademark objection, brand registration, TM class",
      jobs: "Brand Strategist, Legal Associate",
    },
  ];

  const staff: Staff[] = [
    {
      id: "demo-owner",
      name: "Demo Workspace",
      email: "demo@nolegalpaisa.in",
      role: "Admin",
      active: true,
    },
  ];

  const sampleSeeds: Array<
    Partial<LeadInput> & {
      id: string;
      name: string;
      title: string;
      company: string;
      verified: string[];
      createdOffset: number;
      followUpOffset: number | null;
    }
  > = [
    {
      id: "sample-1",
      name: "Ananya Verma",
      title: "Co-Founder & CTO",
      company: "FinLedger Cloud",
      city: "Bengaluru",
      linkedInUrl: "https://www.linkedin.com/in/ananya-verma-demo",
      email: "ananya@finledger.example",
      categoryId: "dpdp",
      signal: "Raised funding",
      evidence: "Announced $3.2M seed round and hiring enterprise security lead.",
      source: "LinkedIn post",
      sourceUrl: "https://www.linkedin.com/",
      notes: "Need DPDP readiness checklist before enterprise bank onboarding.",
      stage: "Qualified",
      verified: ["identity", "role", "company", "signal"],
      createdOffset: -72,
      followUpOffset: -2,
    },
    {
      id: "sample-2",
      name: "Rohan Kulkarni",
      title: "Head of People",
      company: "Kinetix Logistics",
      city: "Pune",
      linkedInUrl: "https://www.linkedin.com/in/rohan-kulkarni-demo",
      email: "rohan@kinetix.example",
      categoryId: "posh",
      signal: "Hiring",
      evidence: "Team crossed 45 employees; posted 6 new ops roles this month.",
      source: "LinkedIn jobs",
      sourceUrl: "https://www.linkedin.com/",
      notes: "Looking for external IC member + annual awareness session.",
      stage: "Contacted",
      verified: ["identity", "role", "company", "contact"],
      createdOffset: -48,
      followUpOffset: 18,
    },
    {
      id: "sample-3",
      name: "Meera Nair",
      title: "Founder",
      company: "VedaSkin Naturals",
      city: "Mumbai",
      linkedInUrl: "https://www.linkedin.com/in/meera-nair-demo",
      email: "meera@vedaskin.example",
      categoryId: "trademark",
      signal: "Asked for help",
      evidence: "Asked in D2C founders group about TM Class 3 objection reply.",
      source: "Community post",
      sourceUrl: "https://www.linkedin.com/",
      notes: "Sent initial note on response timeline.",
      stage: "Meeting",
      verified: ["identity", "role", "company", "contact", "signal"],
      createdOffset: -36,
      followUpOffset: 4,
    },
    {
      id: "sample-4",
      name: "Siddharth Jain",
      title: "Co-Founder",
      company: "StackPulse AI",
      city: "Gurugram",
      linkedInUrl: "https://www.linkedin.com/in/siddharth-jain-demo",
      email: "",
      categoryId: "incorporation",
      signal: "New company",
      evidence: "Launched beta product and preparing Delaware/India structure.",
      source: "Manual entry",
      sourceUrl: "",
      notes: "",
      stage: "New",
      verified: ["identity", "role"],
      createdOffset: -12,
      followUpOffset: null,
    },
  ];

  const leads: Lead[] = sampleSeeds.map((s) => {
    const checks = makeChecks(s.verified);
    const input: LeadInput = {
      name: s.name,
      title: s.title,
      company: s.company,
      city: s.city ?? "",
      linkedInUrl: s.linkedInUrl ?? "",
      email: s.email ?? "",
      categoryId: s.categoryId ?? "dpdp",
      signal: s.signal ?? "None",
      evidence: s.evidence ?? "",
      source: s.source ?? "Manual entry",
      sourceUrl: s.sourceUrl ?? "",
      notes: s.notes ?? "",
      stage: s.stage ?? "New",
      ownerId: "demo-owner",
      followUpAt: s.followUpOffset !== null ? nowIso(s.followUpOffset) : null,
      approved: true,
      doNotContact: false,
      isSample: true,
      version: 1,
      checks: {},
    };
    return {
      ...input,
      id: s.id,
      createdAt: nowIso(s.createdOffset),
      updatedAt: nowIso(s.createdOffset + 2),
      deletedAt: null,
      fitScore: computeFit(input),
      credibilityScore: computeCredibility(checks),
      checks,
    };
  });

  return {
    staff,
    categories,
    leads,
    searches: [
      {
        id: "search-1",
        staffId: "demo-owner",
        name: "DPDP SaaS Founders (India)",
        criteria: JSON.stringify({
          titles: "Founder, CTO, VP Engineering",
          keywords: "DPDP, privacy, SaaS",
          phrases: "DPDP compliance",
          jobs: "",
          city: "India",
          network: "",
          time: "week",
          companyType: "",
          size: "",
          exclude: "",
          removeSeekers: true,
          removeSellers: true,
          categoryId: "dpdp",
        }),
      },
    ],
    outreach: [
      {
        id: "outreach-1",
        leadId: "sample-2",
        staffId: "demo-owner",
        channel: "LinkedIn",
        subject: "POSH IC setup for Kinetix Logistics",
        message:
          "Hi Rohan, noticed Kinetix is scaling the ops team in Pune. Happy to share a quick checklist for POSH Internal Committee setup.",
        sentAt: nowIso(-20),
      },
    ],
    settings: {
      dailyInviteLimit: "20",
      dailyAiLimit: "50",
      retentionDays: "180",
      autoArchive: false,
    },
    geminiKey: "",
  };
}

function loadState(): DemoState {
  if (typeof localStorage === "undefined") return defaultState();
  try {
    const raw = localStorage.getItem(STORAGE_KEY);
    if (!raw) {
      const init = defaultState();
      localStorage.setItem(STORAGE_KEY, JSON.stringify(init));
      return init;
    }
    return JSON.parse(raw) as DemoState;
  } catch {
    return defaultState();
  }
}

function saveState(state: DemoState) {
  if (typeof localStorage === "undefined") return;
  localStorage.setItem(STORAGE_KEY, JSON.stringify(state));
}

function buildOverview(state: DemoState): Overview {
  const active = state.leads.filter((l) => !l.deletedAt);
  const now = Date.now();
  return {
    total: active.length,
    hot: active.filter((l) => l.fitScore >= 70).length,
    due: active.filter(
      (l) =>
        l.followUpAt &&
        new Date(l.followUpAt).getTime() <= now &&
        !["Won", "Lost"].includes(l.stage),
    ).length,
    won: active.filter((l) => l.stage === "Won").length,
    invites: state.outreach.length,
    inviteLimit: 20,
    sampleCount: active.filter((l) => l.isSample).length,
    retentionDue: 0,
    stages: STAGES.map((stage) => ({
      stage,
      count: active.filter((l) => l.stage === stage).length,
    })),
    aiRequests: 0,
    aiTokens: 0,
    aiLimit: 50,
    outreach: state.outreach.length,
    meetings: active.filter((l) => l.stage === "Meeting").length,
  };
}

function buildDiscoveryLinks(c: Criteria): SearchLink[] {
  const terms = [c.titles, c.keywords, c.phrases, c.city]
    .map((s) => s.trim())
    .filter(Boolean);
  const query = terms.join(" ");
  const encoded = encodeURIComponent(query || "Founder India");
  const xray = encodeURIComponent(
    `site:linkedin.com/in ${terms.map((t) => `"${t}"`).join(" ")}`.trim(),
  );
  const postsQuery = encodeURIComponent(
    [c.keywords, c.phrases, c.city].filter(Boolean).join(" ") || "DPDP India",
  );
  return [
    {
      name: "LinkedIn People Search",
      type: "LinkedIn",
      description: "Find matching decision-makers directly on LinkedIn.",
      query,
      url: `https://www.linkedin.com/search/results/people/?keywords=${encoded}`,
    },
    {
      name: "LinkedIn Posts & Signals",
      type: "Posts",
      description: "Find recent posts mentioning your target keywords.",
      query: decodeURIComponent(postsQuery),
      url: `https://www.linkedin.com/search/results/content/?keywords=${postsQuery}`,
    },
    {
      name: "Google X-Ray LinkedIn Profiles",
      type: "Web",
      description: "Search public LinkedIn profiles via Google.",
      query: decodeURIComponent(xray),
      url: `https://www.google.com/search?q=${xray}`,
    },
  ];
}

export function exportDemoCsv() {
  const state = loadState();
  const rows = state.leads
    .filter((l) => !l.deletedAt)
    .map((l) => ({
      Name: l.name,
      Title: l.title,
      Company: l.company,
      City: l.city,
      Email: l.email,
      LinkedIn: l.linkedInUrl,
      Stage: l.stage,
      Signal: l.signal,
      FitScore: l.fitScore,
      CredibilityScore: l.credibilityScore,
      Notes: l.notes,
    }));
  const csv = Papa.unparse(rows);
  const blob = new Blob([csv], { type: "text/csv;charset=utf-8;" });
  const url = URL.createObjectURL(blob);
  const a = document.createElement("a");
  a.href = url;
  a.download = "lead-desk-export.csv";
  document.body.appendChild(a);
  a.click();
  a.remove();
  URL.revokeObjectURL(url);
}

export async function staticDemoRequest<T = any>(
  path: string,
  options: RequestInit = {},
): Promise<T> {
  const method = (options.method || "GET").toUpperCase();
  const body = options.body ? JSON.parse(String(options.body)) : {};
  const state = loadState();

  const [cleanPath, queryString = ""] = path.split("?");
  const params = new URLSearchParams(queryString);

  if (cleanPath === "/workspace") {
    return {
      authenticated: true,
      user: state.staff[0],
      linkedinReady: false,
      publicShare: false,
      localOwnerConsole: true,
    } as T;
  }

  if (cleanPath === "/auth/logout" && method === "POST") {
    localStorage.removeItem(STORAGE_KEY);
    return { ok: true } as T;
  }

  if (cleanPath === "/staff") {
    if (method === "GET") return state.staff as T;
    if (method === "POST") {
      const member: Staff = {
        id: `staff-${Date.now()}`,
        name: body.name || "Team Member",
        email: body.email || "",
        role: body.role === "Admin" ? "Admin" : "Staff",
        active: true,
      };
      state.staff.push(member);
      saveState(state);
      return member as T;
    }
  }

  const staffActiveMatch = cleanPath.match(/^\/staff\/([^/]+)\/active$/);
  if (staffActiveMatch && method === "POST") {
    const id = staffActiveMatch[1];
    state.staff = state.staff.map((s) =>
      s.id === id ? { ...s, active: !!body.active } : s,
    );
    saveState(state);
    return { ok: true } as T;
  }

  if (cleanPath === "/categories") {
    if (method === "GET") return state.categories as T;
    if (method === "POST") {
      const cat: Category = {
        id: body.id || `cat-${Date.now()}`,
        name: body.name || "New Category",
        group: body.group || "Custom",
        audience: body.audience || "",
        signal: body.signal || "None",
        titles: body.titles || "",
        keywords: body.keywords || "",
        phrases: body.phrases || "",
        jobs: body.jobs || "",
      };
      state.categories.push(cat);
      saveState(state);
      return cat as T;
    }
  }

  if (cleanPath === "/leads") {
    if (method === "GET") {
      const trash = params.get("trash") === "true";
      return state.leads.filter((l) => (trash ? !!l.deletedAt : !l.deletedAt)) as T;
    }
    if (method === "POST") {
      const checks = makeChecks(
        Object.entries(body.checks || {})
          .filter(([, v]) => !!v)
          .map(([k]) => k),
      );
      const lead: Lead = {
        id: `lead-${Date.now()}`,
        name: body.name || "Unnamed Lead",
        title: body.title || "",
        company: body.company || "",
        city: body.city || "",
        linkedInUrl: body.linkedInUrl || "",
        email: body.email || "",
        categoryId: body.categoryId || state.categories[0]?.id || "dpdp",
        signal: body.signal || "None",
        evidence: body.evidence || "",
        source: body.source || "Manual entry",
        sourceUrl: body.sourceUrl || "",
        notes: body.notes || "",
        stage: body.stage || "New",
        ownerId: body.ownerId || state.staff[0].id,
        followUpAt: body.followUpAt ?? null,
        createdAt: nowIso(),
        updatedAt: nowIso(),
        deletedAt: null,
        approved: !!body.approved,
        doNotContact: !!body.doNotContact,
        isSample: !!body.isSample,
        fitScore: computeFit(body),
        credibilityScore: computeCredibility(checks),
        version: 1,
        checks,
      };
      state.leads.unshift(lead);
      saveState(state);
      return lead as T;
    }
  }

  const leadMatch = cleanPath.match(/^\/leads\/([^/]+)$/);
  if (leadMatch) {
    const id = leadMatch[1];
    const idx = state.leads.findIndex((l) => l.id === id);
    if (idx === -1) throw new Error("Lead not found.");
    if (method === "GET") return state.leads[idx] as T;
    if (method === "PUT") {
      const prev = state.leads[idx];
      const checks = makeChecks(
        Object.entries(body.checks || {})
          .filter(([, v]) => !!v)
          .map(([k]) => k),
      );
      const updated: Lead = {
        ...prev,
        ...body,
        id: prev.id,
        createdAt: prev.createdAt,
        updatedAt: nowIso(),
        version: prev.version + 1,
        fitScore: computeFit({ ...prev, ...body }),
        credibilityScore: computeCredibility(checks),
        checks,
      };
      state.leads[idx] = updated;
      saveState(state);
      return updated as T;
    }
    if (method === "DELETE") {
      state.leads[idx] = { ...state.leads[idx], deletedAt: nowIso() };
      saveState(state);
      return { ok: true } as T;
    }
  }

  const restoreMatch = cleanPath.match(/^\/leads\/([^/]+)\/restore$/);
  if (restoreMatch && method === "POST") {
    const id = restoreMatch[1];
    state.leads = state.leads.map((l) =>
      l.id === id ? { ...l, deletedAt: null, updatedAt: nowIso() } : l,
    );
    saveState(state);
    return { ok: true } as T;
  }

  const purgeMatch = cleanPath.match(/^\/leads\/([^/]+)\/purge$/);
  if (purgeMatch && method === "DELETE") {
    const id = purgeMatch[1];
    state.leads = state.leads.filter((l) => l.id !== id);
    saveState(state);
    return { ok: true } as T;
  }

  const outreachMatch = cleanPath.match(/^\/leads\/([^/]+)\/outreach$/);
  if (outreachMatch) {
    const leadId = outreachMatch[1];
    if (method === "GET") {
      return state.outreach.filter((o) => o.leadId === leadId) as T;
    }
    if (method === "POST") {
      const item: Outreach = {
        id: `out-${Date.now()}`,
        leadId,
        staffId: state.staff[0].id,
        channel: body.channel || "LinkedIn",
        subject: body.subject || "",
        message: body.message || "",
        sentAt: nowIso(),
      };
      state.outreach.unshift(item);
      saveState(state);
      return item as T;
    }
  }

  if (cleanPath === "/samples" && method === "POST") {
    const fresh = defaultState().leads;
    const existingIds = new Set(state.leads.map((l) => l.id));
    for (const l of fresh) {
      if (!existingIds.has(l.id)) state.leads.push(l);
    }
    saveState(state);
    return { ok: true } as T;
  }

  if (cleanPath === "/overview") return buildOverview(state) as T;

  if (cleanPath === "/integrations") {
    const integration: Integration = {
      geminiConfigured: !!state.geminiKey,
      geminiModel: "gemini-2.5-flash",
      linkedinConfigured: false,
      linkedin: null,
      callback: typeof window !== "undefined" ? window.location.origin : "",
    };
    return integration as T;
  }

  if (cleanPath === "/personal/connections") {
    return {
      geminiConfigured: !!state.geminiKey,
      linkedinConfigured: false,
      linkedin: null,
    } as T;
  }

  if (cleanPath === "/personal/gemini") {
    if (method === "POST") {
      state.geminiKey = String(body.key || "").trim();
      saveState(state);
      return { ok: true } as T;
    }
    if (method === "DELETE") {
      state.geminiKey = "";
      saveState(state);
      return { ok: true } as T;
    }
  }

  if (cleanPath === "/personal/linkedin/app") {
    return { configured: false, clientId: "" } as T;
  }

  if (cleanPath === "/desktop/status") {
    return { available: false } as T;
  }

  if (cleanPath === "/settings") return state.settings as T;

  if (cleanPath === "/searches") {
    if (method === "GET") return state.searches as T;
    if (method === "POST") {
      const s: SavedSearch = {
        id: `search-${Date.now()}`,
        staffId: state.staff[0].id,
        name: body.name || "Saved search",
        criteria:
          typeof body.criteria === "string"
            ? body.criteria
            : JSON.stringify(body.criteria || {}),
      };
      state.searches.unshift(s);
      saveState(state);
      return s as T;
    }
  }

  const searchDelMatch = cleanPath.match(/^\/searches\/([^/]+)$/);
  if (searchDelMatch && method === "DELETE") {
    state.searches = state.searches.filter((s) => s.id !== searchDelMatch[1]);
    saveState(state);
    return { ok: true } as T;
  }

  if (cleanPath === "/discovery" && method === "POST") {
    return buildDiscoveryLinks(body as Criteria) as T;
  }

  if (cleanPath === "/ai/build-search" && method === "POST") {
    const text = String(body.text || "").trim();
    return {
      titles: "Founder, CTO, Head of Legal",
      keywords: text || "DPDP compliance",
      phrases: text,
      city: "India",
    } as T;
  }

  if (cleanPath === "/ai/draft-message" && method === "POST") {
    const lead = state.leads.find((l) => l.id === body.leadId);
    const first = (lead?.name || "there").split(" ")[0];
    const company = lead?.company ? ` at ${lead.company}` : "";
    return {
      subject: `Quick note for ${lead?.company || first}`,
      message: `Hi ${first}, noticed your work${company}. Would love to share a concise checklist tailored to your current priorities—happy to send it over if useful.`,
    } as T;
  }

  if (cleanPath === "/ai/extract-leads" && method === "POST") {
    const lines = String(body.text || "")
      .split(/\r?\n/)
      .map((l) => l.trim())
      .filter(Boolean);
    return {
      leads: lines.slice(0, 10).map((line) => {
        const parts = line.split(/\s*[—–|-]\s*|\s*,\s*/);
        return {
          name: parts[0] || line,
          title: parts[1] || "",
          company: parts[2] || "",
          city: parts[3] || "",
        };
      }),
    } as T;
  }

  if (cleanPath === "/ai/extract-screenshot" && method === "POST") {
    throw new Error(
      "Screenshot AI extraction requires the live server backend. Use CSV import or paste text in the GitHub Pages demo.",
    );
  }

  if (cleanPath === "/retention/archive" && method === "POST") {
    return { archived: 0 } as T;
  }

  return { ok: true } as T;
}

