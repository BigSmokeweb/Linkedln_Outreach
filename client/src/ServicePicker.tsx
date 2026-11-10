import { useState } from "react";
import { ChevronDown, ChevronRight, Search } from "lucide-react";
import type { Category } from "./types";

export default function ServicePicker({
  categories,
  selectedId,
  onSelect,
}: {
  categories: Category[];
  selectedId: string;
  onSelect: (service: Category) => void;
}) {
  const [query, setQuery] = useState("");
  const [expanded, setExpanded] = useState(
    categories.find((c) => c.id === selectedId)?.group || "Workspace services",
  );
  const needle = query.trim().toLowerCase();
  const filtered = categories.filter((c) =>
    `${c.name} ${c.group || ""} ${c.audience}`.toLowerCase().includes(needle),
  );
  const groups = [
    ...new Set(
      filtered
        .filter((c) => c.id !== "general")
        .map((c) => c.group || "Workspace services"),
    ),
  ];
  const websiteCount = categories.filter((c) => c.sourceUrl).length;
  function option(c: Category) {
    return (
      <button
        className={"category-option " + (c.id === selectedId ? "selected" : "")}
        key={c.id}
        aria-pressed={c.id === selectedId}
        onClick={() => {
          setExpanded(c.group || "Workspace services");
          onSelect(c);
        }}
      >
        <span className="category-radio">
          {c.id === selectedId && <span />}
        </span>
        <div>
          <strong>{c.name}</strong>
          <small>{c.audience}</small>
        </div>
        <ChevronRight size={14} />
      </button>
    );
  }
  return (
    <aside className="panel category-sidebar" aria-label="Service catalogue">
      <div className="category-heading">
        <span className="step">01</span>
        <div>
          <h2>Choose your service</h2>
          <p>{websiteCount} services from NoLegalPaisa</p>
        </div>
      </div>
      <div className="service-picker-search">
        <Search size={15} />
        <input
          aria-label="Search services"
          placeholder="Search services…"
          value={query}
          onChange={(e) => setQuery(e.target.value)}
        />
      </div>
      <div className="service-picker-list">
        {filtered.filter((c) => c.id === "general").map(option)}
        {groups.map((group, i) => {
          const services = filtered.filter(
            (c) =>
              (c.group || "Workspace services") === group && c.id !== "general",
          );
          const open = !!needle || expanded === group;
          return (
            <section className="service-picker-group" key={group}>
              <button
                className="service-group-toggle"
                aria-expanded={open}
                aria-controls={"service-group-" + i}
                onClick={() => setExpanded(open ? "" : group)}
              >
                <span>{group}</span>
                <small>{services.length}</small>
                {open ? <ChevronDown size={14} /> : <ChevronRight size={14} />}
              </button>
              {open && (
                <div id={"service-group-" + i}>{services.map(option)}</div>
              )}
            </section>
          );
        })}
        {!filtered.length && (
          <p className="service-picker-empty" role="status">
            No matching services. Try GST, trademark or company.
          </p>
        )}
      </div>
      <a
        className="service-picker-source"
        href="https://nolegalpaisa.com/#services"
        target="_blank"
        rel="noreferrer"
      >
        Explore NoLegalPaisa services ↗
      </a>
    </aside>
  );
}
