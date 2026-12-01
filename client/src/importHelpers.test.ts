import { describe, it, expect } from "vitest";
import { previewCsv } from "./importHelpers";
import { emptyLead, parseCsv, mapCsv } from "./lib";

describe("reviewed people CSV", () => {
  it("preserves Unicode, quotes and multiline details when reimported", () => {
    const rows = [
      {
        ...emptyLead,
        name: 'Zoë "Z" Rao',
        title: "Founder",
        company: "Example\nLabs",
        city: "Pune",
        source: "Screenshot review",
      },
    ];
    const result = parseCsv(previewCsv(rows));
    const imported = mapCsv(
      result.rows,
      result.mapping,
      "general",
      "reviewed CSV",
    );
    expect(imported[0]).toMatchObject({
      name: rows[0].name,
      title: "Founder",
      company: rows[0].company,
      city: "Pune",
      linkedInUrl: "",
    });
  });
  it("neutralizes spreadsheet formulas including leading whitespace", () => {
    const result = previewCsv([
      {
        ...emptyLead,
        name: "  =HYPERLINK(1)",
        company: "+cmd",
        email: "@formula",
      },
    ]);
    expect(result).toContain("'  =HYPERLINK");
    expect(result).toContain("'+cmd");
    expect(result).toContain("'@formula");
  });
});
