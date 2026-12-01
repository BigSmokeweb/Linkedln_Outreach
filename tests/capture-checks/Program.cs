using LeadDesk;
using System.Text.Json.Nodes;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

int passed = 0;
void Check(string name, Action test) { test(); passed++; Console.WriteLine("PASS " + name); }
void Assert(bool value) { if (!value) throw new Exception("Assertion failed"); }
void Reject(Action action) { try { action(); } catch (DeskError) { return; } throw new Exception("Expected validation error"); }
Check("People recommendation selects service decision-makers from the entire list", () => {
    var query = Discovery.PeopleQuery(new(Titles: "Data Protection Officer, Head of Compliance, CISO, Founder, CTO", Keywords: "healthtech, fintech, SaaS", CategoryId: "dpdp"));
    Assert(query == "(CTO OR Founder OR CISO) (SaaS OR fintech OR healthtech)");
    Assert(System.Text.RegularExpressions.Regex.Matches(query, @"\bOR\b").Count == 4 && !query.Contains("NOT"));
});
Check("People recommendation follows the selected service", () => {
    Assert(Discovery.PeopleQuery(new(Titles: "CTO, COO, Procurement Head, Head of HR", Keywords: "operations", CategoryId: "contracts")) == "(\"Head of HR\" OR \"Procurement Head\" OR COO) operations");
});
Check("custom searches preserve entered priority and quote multiword roles", () => {
    Assert(Discovery.PeopleQuery(new(Titles: "CTO, cto, Head of Compliance", Keywords: "SaaS")) == "(CTO OR \"Head of Compliance\") SaaS");
    Assert(Discovery.PeopleQuery(new(Titles: "Architect, Designer, Founder", Keywords: "sustainable design, interiors")) == "(Architect OR Designer OR Founder) (\"sustainable design\" OR interiors)");
});
Check("People recommendation has sensible empty-field fallbacks", () => {
    Assert(Discovery.PeopleQuery(new()) == "Founder");
    Assert(Discovery.PeopleQuery(new(Keywords: "fintech")) == "fintech");
    Assert(Discovery.PeopleQuery(new(Titles: "Founder", CompanyType: "SaaS")) == "Founder SaaS");
});
Check("large keyword lists are rejected before recommendation", () => Reject(() => Discovery.PeopleQuery(new(Titles: string.Join(',', Enumerable.Range(1,21).Select(i => "Role" + i))))));
Check("draft context includes captured profile details and source notes", () => {
    var lead = new Lead { Name = "Asha Test", Title = "Website Developer", Company = "Example Co", City = "Mumbai", Notes = "Builds accessible React applications", SourceUrl = "https://www.linkedin.com/search/results/people/" };
    OutreachDrafting.Validate(lead, "LinkedIn message");
    var context = OutreachDrafting.Context(lead, "LinkedIn message", "NoLegalPaisa", "Professional collaboration");
    Assert(context.Contains("Website Developer") && context.Contains("accessible React") && context.Contains("Mumbai") && context.Contains("NoLegalPaisa"));
});
Check("unapproved leads may be drafted without approving outreach", () => OutreachDrafting.Validate(new Lead { Approved = false }, "Email"));
Check("do-not-contact and sample restrictions still apply to drafts", () => { Reject(() => OutreachDrafting.Validate(new Lead { DoNotContact = true }, "Email")); Reject(() => OutreachDrafting.Validate(new Lead { IsSample = true }, "Email")); });
Check("drafts reject unsupported channels", () => Reject(() => OutreachDrafting.Validate(new Lead(), "Direct API send")));
Check("website catalogue has 62 distinct linked services with discovery defaults", () => {
    var services = ServiceCatalog.Services;
    Assert(services.Count == 62 && services.Select(s => s.Id).Distinct().Count() == 62 && services.Select(s => s.SourceUrl).Distinct().Count() == 62);
    Assert(services.Select(s => s.Group).Distinct().Count() == 9);
    foreach (var service in services) {
        Assert(new Uri(service.SourceUrl).Host == "nolegalpaisa.com" && !string.IsNullOrWhiteSpace(service.Name) && !string.IsNullOrWhiteSpace(service.Audience) && !string.IsNullOrWhiteSpace(service.Phrases));
        Assert(!string.IsNullOrWhiteSpace(Discovery.PeopleQuery(new(Titles: service.Titles, Keywords: service.Keywords, CategoryId: service.Id))));
    }
});
Check("catalogue upgrades existing workspaces idempotently without replacing user data", () => {
    using var connection = new SqliteConnection("Data Source=:memory:"); connection.Open();
    using var db = new DeskDb(new DbContextOptionsBuilder<DeskDb>().UseSqlite(connection).Options);
    db.Database.EnsureCreated();
    db.Categories.Add(new Category { Id = "dpdp", Name = "My privacy service", Titles = "Custom CTO" });
    db.Categories.Add(new Category { Id = "custom-service", Name = "User-created service", Keywords = "custom" });
    db.Categories.Add(new Category { Id = "funded", Name = "Funded Startups", Titles = "Existing founder search" });
    db.Leads.Add(new Lead { Id = "existing-lead", Name = "Existing person", CategoryId = "dpdp" });
    db.Settings.Add(new AppSetting { Key = "preserve-setting", Value = "unchanged" });
    db.SaveChanges();
    Seed.Initialize(db).GetAwaiter().GetResult(); Seed.Initialize(db).GetAwaiter().GetResult();
    Assert(db.Categories.Count() == 66 && db.Categories.Find("dpdp")!.Name == "My privacy service" && db.Categories.Find("dpdp")!.Titles == "Custom CTO");
    Assert(db.Categories.Find("custom-service")!.Keywords == "custom" && db.Categories.Find("general") != null);
    Assert(db.Categories.Find("funded")!.Name == "Fundraising Support" && db.Categories.Find("funded")!.Titles == "Existing founder search");
    Assert(db.Leads.Single().CategoryId == "dpdp" && db.Settings.Find("preserve-setting")!.Value == "unchanged");
    db.Categories.Remove(db.Categories.Find("gst-registration-online")!); db.SaveChanges();
    Seed.Initialize(db).GetAwaiter().GetResult(); Assert(db.Categories.Count() == 66);
});
Check("bulk text review removes invented people and fields and duplicate rows", () => {
    var result = System.Text.Json.Nodes.JsonNode.Parse("""{"leads":[{"name":"Anika Rao","company":"Example Labs","email":"invented@example.com"},{"name":"Anika Rao","company":"Example Labs"},{"name":"Invented Person","company":"Example Labs"}]}""")!;
    var reviewed = LeadExtraction.Review(result, "Anika Rao\nFounder\nExample Labs")["leads"]!.AsArray();
    Assert(reviewed.Count == 1 && reviewed[0]!["email"]!.GetValue<string>() == "");
});
Check("screenshot review never supplies hidden LinkedIn profile links", () => {
    var result = System.Text.Json.Nodes.JsonNode.Parse("""{"leads":[{"name":"Example Person","linkedInUrl":"https://www.linkedin.com/in/guessed"}]}""")!;
    Assert(LeadExtraction.Review(result, null)["leads"]![0]!["linkedInUrl"]!.GetValue<string>() == "");
});
Check("image inputs reject spoofed MIME types bad base64 and oversized payloads", () => {
    foreach (var input in new[] { new ScreenshotInput("image/svg+xml", "AAAA"), new ScreenshotInput("image/png", "not base64!"), new ScreenshotInput("image/jpeg", Convert.ToBase64String(new byte[30])), new ScreenshotInput("image/png", new string('A', 1_600_001)) }) {
        bool rejected = false; try { LeadExtraction.ImagePart(input); } catch (DeskError) { rejected = true; } Assert(rejected);
    }
    LeadExtraction.ImagePart(new("image/png", "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+jD1sAAAAASUVORK5CYII="));
});
Console.WriteLine($"{passed} capture and drafting checks passed.");
