using System.Text.Json;

namespace LeadDesk;

public sealed class CatalogService : Category
{
    public string Group { get; set; } = "";
    public string SourceUrl { get; set; } = "";
}

public static class ServiceCatalog
{
    sealed class Snapshot { public CatalogService[] Services { get; set; } = []; }
    public static IReadOnlyList<CatalogService> Services { get; } = Load();
    static readonly Dictionary<string, CatalogService> Index = Services.ToDictionary(s => s.Id);
    static readonly Dictionary<string, int> Positions = Services.Select((s, i) => (s.Id, i)).ToDictionary(x => x.Id, x => x.i);
    static readonly Dictionary<string, string> LegacyLabels = new()
    {
        ["protection"] = "Legal Protection Plan", ["closure"] = "Company Closure",
        ["dpdp"] = "RAAJAH DPDP Compliance", ["funded"] = "Funded Startups",
        ["exit"] = "Founder's Exit"
    };
    static CatalogService[] Load()
    {
        using var stream = typeof(ServiceCatalog).Assembly.GetManifestResourceStream("LeadDesk.service-catalog.json") ?? throw new InvalidOperationException("Service catalogue is missing.");
        return JsonSerializer.Deserialize<Snapshot>(stream, new JsonSerializerOptions(JsonSerializerDefaults.Web))?.Services ?? throw new InvalidOperationException("Service catalogue is invalid.");
    }
    public static object Public(Category category) => new
    {
        category.Id, category.Name, category.Audience, category.Signal,
        category.Titles, category.Keywords, category.Phrases, category.Jobs,
        group = category.Id == "general" ? "Start here" : Index.GetValueOrDefault(category.Id)?.Group ?? "Workspace services",
        sourceUrl = Index.GetValueOrDefault(category.Id)?.SourceUrl ?? ""
    };
    public static int Position(string id) => id == "general" ? -1 : Positions.GetValueOrDefault(id, int.MaxValue);
    public static async Task AddMissing(DeskDb db)
    {
        var existing = await Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.ToDictionaryAsync(db.Categories, c => c.Id);
        foreach (var service in Services)
        {
            if (existing.TryGetValue(service.Id, out var current))
            {
                // Adopt the website label only for untouched legacy labels; preserve custom names/defaults.
                if (LegacyLabels.GetValueOrDefault(service.Id) == current.Name) current.Name = service.Name;
                continue;
            }
            // Copy data into the existing entity type: no schema change or replacement of user data.
            db.Categories.Add(new Category { Id = service.Id, Name = service.Name, Audience = service.Audience, Signal = service.Signal, Titles = service.Titles, Keywords = service.Keywords, Phrases = service.Phrases, Jobs = service.Jobs });
        }
        await db.SaveChangesAsync();
    }
}
