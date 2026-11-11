using LeadDesk;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.FileProviders;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

var portable = File.Exists(Path.Combine(AppContext.BaseDirectory, "portable.json"));
var builder = WebApplication.CreateBuilder(new WebApplicationOptions { Args = args, ContentRootPath = portable ? AppContext.BaseDirectory : null });
if (portable)
{
    builder.Configuration["Desktop:Enabled"] = "true";
    builder.Configuration["DataDirectory"] = DesktopHosting.DefaultDirectory;
    builder.Configuration["Database:Provider"] = "Sqlite";
    builder.Configuration["Database:ConnectionString"] = new Microsoft.Data.Sqlite.SqliteConnectionStringBuilder { DataSource = Path.Combine(DesktopHosting.DefaultDirectory, "workspace.db") }.ToString();
}
builder.Configuration.AddJsonFile("appsettings.Local.json", optional: true, reloadOnChange: false).AddEnvironmentVariables().AddCommandLine(args);
var dataDirectory = Path.GetFullPath(builder.Configuration["DataDirectory"] ?? ".data");
if (DesktopHosting.Command(builder.Configuration, dataDirectory)) return;
DesktopHosting.Configure(builder, dataDirectory);
Directory.CreateDirectory(dataDirectory); Directory.CreateDirectory(Path.Combine(dataDirectory, "keys"));
builder.Services.AddDataProtection().PersistKeysToFileSystem(new DirectoryInfo(Path.Combine(dataDirectory, "keys"))).SetApplicationName("NoLegalPaisa.LeadDesk");
builder.Services.AddSingleton<WorkspaceHost>(); builder.Services.AddScoped<WorkspaceAccess>(); builder.Services.AddScoped<RootSettings>();
builder.Services.AddScoped<DeskDb>(sp => sp.GetRequiredService<WorkspaceHost>().Open(sp.GetRequiredService<WorkspaceAccess>().Current));
builder.Services.AddScoped<SettingsService>(); builder.Services.AddScoped<GeminiService>(); builder.Services.AddHttpClient();
builder.Services.AddHttpContextAccessor(); builder.Services.AddScoped<PersonalConnections>();
builder.Services.ConfigureHttpJsonOptions(o => o.SerializerOptions.PropertyNamingPolicy = JsonNamingPolicy.CamelCase);
builder.Services.AddScoped<BrowserCaptureService>();
builder.Services.AddScoped<CapturePreparationService>();
builder.WebHost.ConfigureKestrel(o => o.Limits.MaxRequestBodySize = 2_000_000);
var app = builder.Build();
DesktopHosting.Started(app, dataDirectory);
await app.Services.GetRequiredService<WorkspaceHost>().Initialize();
app.Use(async (ctx, next) =>
{
    ctx.Response.Headers["X-Content-Type-Options"] = "nosniff"; ctx.Response.Headers["Referrer-Policy"] = "strict-origin-when-cross-origin"; ctx.Response.Headers["X-Frame-Options"] = "DENY";
    ctx.Response.Headers["Content-Security-Policy"] = "default-src 'self'; script-src 'self'; style-src 'self' 'unsafe-inline'; img-src 'self' data:; connect-src 'self'; frame-ancestors 'none'; base-uri 'self'; form-action 'self'";
    if (ctx.Request.Path.StartsWithSegments("/api") || ctx.Request.Path.StartsWithSegments("/auth")) ctx.Response.Headers.CacheControl = "no-store";
    try
    {
        if (ctx.Request.Path == "/auth/linkedin/callback") { if (ctx.Request.Headers["X-Lead-Desk-Public-Origin"].Count != 0 || ctx.Connection.RemoteIpAddress is not System.Net.IPAddress remote || !System.Net.IPAddress.IsLoopback(remote)) throw new DeskError("Use the local owner console for this callback.", 403); var ownerScope = app.Services.GetRequiredService<WorkspaceHost>().LocalOwner(); ctx.Items["WorkspaceScope"] = ownerScope; ctx.Items["WorkspaceOwnerId"] = ownerScope.OwnerId; }
        var extensionRoute = BrowserCaptureService.IsExtensionRoute(ctx.Request.Path);
        if (extensionRoute)
        {
            var origin = ctx.Request.Headers.Origin.ToString();
            if (HttpMethods.IsOptions(ctx.Request.Method))
            {
                if (!origin.StartsWith("chrome-extension://") || !BrowserCaptureService.ExtensionIdValid(origin[19..])) throw new DeskError("Extension origin required.", 403);
                ctx.Response.Headers.AccessControlAllowOrigin = origin;
                ctx.Response.Headers.AccessControlAllowHeaders = "Content-Type, X-Lead-Desk-Extension, X-Lead-Desk-Capture";
                ctx.Response.Headers.AccessControlAllowMethods = "POST, GET, OPTIONS";
                ctx.Response.StatusCode = 204; return;
            }
            BrowserCaptureService.RequestExtension(ctx);
            string captureWorkspace;
            if (ctx.Request.Path == "/api/browser-capture/pair") { ctx.Request.EnableBuffering(); PairInput? pair; try { pair = await JsonSerializer.DeserializeAsync<PairInput>(ctx.Request.Body, new JsonSerializerOptions(JsonSerializerDefaults.Web)); } catch (JsonException) { throw new DeskError("Invalid pairing request."); } finally { ctx.Request.Body.Position = 0; } captureWorkspace = BrowserCaptureService.WorkspaceForCode(pair?.Code ?? ""); }
            else captureWorkspace = BrowserCaptureService.WorkspaceForToken(ctx.Request.Headers["X-Lead-Desk-Capture"].ToString(), app.Services.GetRequiredService<WorkspaceHost>().OwnerKey);
            await ctx.RequestServices.GetRequiredService<WorkspaceAccess>().Select(ctx, captureWorkspace);
            if (origin != "") { ctx.Response.Headers.AccessControlAllowOrigin = origin; ctx.Response.Headers.Vary = "Origin"; }
            if (ctx.Request.Path != "/api/browser-capture/pair") await ctx.RequestServices.GetRequiredService<BrowserCaptureService>().Authorize(ctx);
        }
        if (!extensionRoute && ctx.Request.Path.StartsWithSegments("/api") && ctx.Request.Path != "/api/health" && ctx.Request.Path != "/api/personal/linkedin/start" && ctx.Request.Path != "/api/personal/linkedin/app" && ctx.Request.Path != "/api/auth/logout")
        {
            var selected = await ctx.RequestServices.GetRequiredService<WorkspaceAccess>().Select(ctx);
            if (!selected && ctx.Request.Path != "/api/workspace") throw new DeskError("Sign in with LinkedIn to open your private workspace.", 401);
        }
        if (!extensionRoute && ctx.Request.Path.StartsWithSegments("/api") && (HttpMethods.IsPost(ctx.Request.Method) || HttpMethods.IsPut(ctx.Request.Method) || HttpMethods.IsDelete(ctx.Request.Method)))
        {
            if (ctx.Request.Headers["X-Lead-Desk"] != "1") throw new DeskError("Invalid request. Refresh the app and try again.", 403);
            var origin = ctx.Request.Headers.Origin.ToString(); var same = ctx.Request.Scheme + "://" + ctx.Request.Host; var dev = app.Environment.IsDevelopment() && origin == "http://127.0.0.1:5173";
            if (origin != "" && !origin.Equals(same, StringComparison.OrdinalIgnoreCase) && !dev) throw new DeskError("Cross-origin request rejected.", 403);
        }
        await next();
    }
    catch (DeskError e) { ctx.Response.StatusCode = e.Status; await ctx.Response.WriteAsJsonAsync(new { error = e.Message }); }
    catch (DbUpdateConcurrencyException) { ctx.Response.StatusCode = 409; await ctx.Response.WriteAsJsonAsync(new { error = "Someone else updated this lead. Refresh it before saving again." }); }
    catch (BadHttpRequestException) { ctx.Response.StatusCode = 400; await ctx.Response.WriteAsJsonAsync(new { error = "The request is invalid or too large." }); }
    catch (Exception e) { app.Logger.LogError("Request failed: {Type}", e.GetType().Name); ctx.Response.StatusCode = 500; await ctx.Response.WriteAsJsonAsync(new { error = "The server could not finish this action. Check the server logs and try again." }); }
});
app.MapGet("/api/health", () => new { status = "ok", version = "1.0.0" });
var leadGate = new SemaphoreSlim(1, 1);
app.MapGet("/api/workspace", async (HttpContext c, PersonalConnections personal, RootSettings provider) => { if (c.Items["WorkspaceScope"] is not WorkspaceScope scope) { var ready = personal.OwnAppReady; return Results.Ok(new { authenticated = false, user = (object?)null, access = "signin", linkedinReady = ready }); } var db = c.RequestServices.GetRequiredService<DeskDb>(); var staff = await c.Staff(db); return Results.Ok(new { authenticated = true, user = new { staff.Id, name = scope.Identity?.Name ?? staff.Name, email = scope.Identity?.Email ?? staff.Email, staff.Role, staff.Active }, access = scope.LocalConsole ? "owner-console" : "private", localOwnerConsole = scope.LocalConsole }); });
app.MapGet("/auth/linkedin/callback", LinkedInOAuth.Callback);
app.MapGet(PersonalConnections.CallbackPath, (PersonalConnections personal, RootSettings settings, IHttpClientFactory factory) => personal.FinishLinkedIn(settings, factory));
var api = app.MapGroup("/api");
api.MapGet("/desktop/status", (IConfiguration config) => new { enabled = DesktopHosting.Enabled(config), secureUrl = DesktopHosting.Enabled(config) ? DesktopHosting.SecureUrl(config) : "" });
api.MapGet("/personal/connections", (PersonalConnections personal, SettingsService settings, RootSettings provider) => personal.Status(settings, provider));
api.MapPost("/personal/gemini", async (PersonalKeyInput input, HttpContext c, PersonalConnections personal, GeminiService ai, SettingsService settings, DeskDb db) => { await personal.ConnectGemini(input.Key, ai, c.UserId(), settings, db); return Results.Ok(new { ok = true }); });
api.MapDelete("/personal/gemini", async (PersonalConnections personal, SettingsService settings, DeskDb db) => { await settings.Set("geminiKey", ""); await db.SaveChangesAsync(); personal.Clear("Gemini"); return Results.Ok(new { ok = true }); });
api.MapGet("/personal/linkedin/app", (PersonalConnections personal) => personal.AppStatus());
api.MapPost("/personal/linkedin/app", (PersonalAppInput input, PersonalConnections personal) => { personal.SaveApp(input); return Results.Ok(new { ok = true }); });
api.MapPost("/personal/linkedin/start", async (PersonalConnections personal, RootSettings settings) => new { url = await personal.StartLinkedIn(settings) });
api.MapPost("/auth/logout", async (PersonalConnections personal, WorkspaceHost workspaces) => { if (personal.LinkedIn is PersonalLinkedIn identity) await workspaces.Revoke(identity); personal.Clear("LinkedIn"); personal.Clear("Gemini"); personal.Clear("State"); personal.Clear("App"); return Results.Ok(new { ok = true }); });
api.MapDelete("/personal/linkedin", async (PersonalConnections personal, WorkspaceHost workspaces) => { if (personal.LinkedIn is PersonalLinkedIn identity) await workspaces.Revoke(identity); personal.Clear("LinkedIn"); personal.Clear("Gemini"); personal.Clear("State"); personal.Clear("App"); return Results.Ok(new { ok = true }); });
api.MapGet("/browser-capture", async (BrowserCaptureService capture) => await capture.Status());
api.MapPost("/browser-capture/pairing-code", (BrowserCaptureService capture) => capture.NewCode());
api.MapDelete("/browser-capture/pairing", async (HttpContext c, BrowserCaptureService capture) => { await capture.Revoke(c); return Results.Ok(new { ok = true }); });
api.MapPost("/browser-capture/pair", async (PairInput input, HttpContext c, BrowserCaptureService capture) => await capture.Pair(input, c));
api.MapGet("/browser-capture/status", () => new { paired = true });
api.MapPost("/browser-capture/import-many", async (PeopleCaptureInput input, HttpContext c, DeskDb db, SettingsService settings) =>
{
    // Validate the entire batch before any write. No AI or per-profile requests are needed.
    var rows = CaptureRules.PreparePeople(input);
    var actor = await c.Staff(db);
    await leadGate.WaitAsync();
    try
    {
        var existing = await db.Leads.Where(x => x.DeletedAt == null).ToListAsync();
        var cities = await settings.Get("targetCities"); var imported = 0; var duplicates = 0;
        var records = new List<object>();
        foreach (var row in rows)
        {
            var match = existing.FirstOrDefault(l => Leads.Duplicate(l, row));
            if (match != null) { duplicates++; records.Add(new { id = match.Id, name = match.Name, duplicate = true }); continue; }
            var lead = new Lead(); Leads.Apply(lead, row with { OwnerId = actor.Id }, actor.Id, cities);
            db.Leads.Add(lead); existing.Add(lead); imported++;
            records.Add(new { id = lead.Id, name = lead.Name, duplicate = false });
        }
        await db.SaveChangesAsync();
        return Results.Ok(new { imported, duplicates, total = rows.Count, records });
    }
    finally { leadGate.Release(); }
});
api.MapPost("/ai/prepare-lead", async (CaptureInput input, HttpContext c, CapturePreparationService capture) => await capture.Prepare(input, c.UserId()));
api.MapPost("/browser-capture/import", async (CaptureInput input, HttpContext c, DeskDb db, SettingsService settings, CapturePreparationService capture) =>
{
    CaptureRules.Validate(input);
    var actor = await c.Staff(db);
    // A known profile can be reopened without consuming another AI request.
    if (input.SourceUrl != "" && new Uri(input.SourceUrl).AbsolutePath.StartsWith("/in/"))
    {
        var profile = Leads.Url(input.SourceUrl, true);
        var match = await db.Leads.Include(x => x.Checks).FirstOrDefaultAsync(x => x.DeletedAt == null && x.LinkedInUrl == profile);
        if (match != null) return Results.Ok(new { lead = match, duplicate = true, relationship = "existing", assessment = "This profile is already in your pipeline." });
    }
    var prepared = await capture.Prepare(input, actor.Id);
    await leadGate.WaitAsync();
    try
    {
        var existing = await db.Leads.Include(x => x.Checks).Where(x => x.DeletedAt == null).ToListAsync();
        var duplicate = existing.FirstOrDefault(l => CaptureRules.Duplicate(l, prepared.Lead));
        if (duplicate != null) return Results.Ok(new { lead = duplicate, duplicate = true, prepared.Relationship, prepared.Assessment });
        var lead = new Lead();
        Leads.Apply(lead, prepared.Lead with { OwnerId = actor.Id }, actor.Id, await settings.Get("targetCities"));
        db.Leads.Add(lead);
        await db.SaveChangesAsync();
        return Results.Ok(new { lead, duplicate = false, prepared.Relationship, prepared.Assessment });
    }
    finally { leadGate.Release(); }
});
api.AddEndpointFilter(async (context, next) => { var path = context.HttpContext.Request.Path; if (path != "/api/personal/linkedin/start" && path != "/api/personal/linkedin/app" && path != "/api/auth/logout") await context.HttpContext.Staff(context.HttpContext.RequestServices.GetRequiredService<DeskDb>()); return await next(context); });
api.MapGet("/staff", async (DeskDb db) => await db.Staff.Select(s => new { s.Id, s.Name, s.Email, s.Role, s.Active }).ToListAsync());
api.MapPost("/staff", async (StaffRequest i, HttpContext c, DeskDb db) => { var actor = await c.Admin(db); ValidatePerson(i.Name, i.Email); var email = Security.Email(i.Email, true); if (await db.Staff.AnyAsync(x => x.Email == email)) throw new DeskError("That email is already registered.", 409); var s = new Staff { Name = i.Name.Trim(), Email = email, Role = "Staff" }; db.Staff.Add(s); await db.SaveChangesAsync(); return Results.Ok(Security.Public(s)); });
api.MapPost("/staff/{id}/active", async (string id, Dictionary<string, bool> input, HttpContext c, DeskDb db) => { var actor = await c.Admin(db); if (id == actor.Id) throw new DeskError("The workspace owner must remain active."); var s = await db.Staff.FindAsync(id) ?? throw new DeskError("Team member not found.", 404); s.Active = input.GetValueOrDefault("active"); await db.SaveChangesAsync(); return Results.Ok(Security.Public(s)); });
api.MapGet("/categories", async (DeskDb db) => { var list = await db.Categories.ToListAsync(); return list.OrderBy(c => ServiceCatalog.Position(c.Id)).ThenBy(c => c.Name).Select(ServiceCatalog.Public); });
api.MapPost("/categories", async (Category category, HttpContext c, DeskDb db) => { var actor = await c.Admin(db); if (string.IsNullOrWhiteSpace(category.Name) || category.Name.Length > 120) throw new DeskError("Enter a category name up to 120 characters."); category.Id = Guid.NewGuid().ToString(); db.Categories.Add(category); await db.SaveChangesAsync(); return Results.Ok(category); });
api.MapGet("/leads", async (bool? trash, DeskDb db) => await db.Leads.Include(x => x.Checks).Where(x => trash == true ? x.DeletedAt != null : x.DeletedAt == null).OrderByDescending(x => x.FitScore).ThenByDescending(x => x.CreatedAt).ToListAsync());
api.MapGet("/leads/{id}", async (string id, DeskDb db) => await Leads.Get(db, id));
api.MapPost("/leads", async (LeadInput i, HttpContext c, DeskDb db, SettingsService settings) =>
{
    var actor = await c.Staff(db); Leads.Validate(i); await ValidateLeadReferences(i, actor, db); await leadGate.WaitAsync(); try { var all = await db.Leads.Where(x => x.DeletedAt == null).ToListAsync(); if (all.Any(l => Leads.Duplicate(l, i))) throw new DeskError("This person is already in your pipeline.", 409); var l = new Lead(); Leads.Apply(l, i with { OwnerId = i.OwnerId == "" ? actor.Id : i.OwnerId }, actor.Id, await settings.Get("targetCities")); db.Leads.Add(l); await db.SaveChangesAsync(); return Results.Ok(l); } finally { leadGate.Release(); }
});
api.MapPut("/leads/{id}", async (string id, LeadInput i, HttpContext c, DeskDb db, SettingsService settings) =>
{
    var actor = await c.Staff(db); Leads.Validate(i); var l = await Leads.Get(db, id); Leads.Editable(actor, l); await ValidateLeadReferences(i, actor, db); if (i.Version != l.Version) throw new DeskError("This lead changed since you opened it. Close and reopen it before saving.", 409);
    await leadGate.WaitAsync(); try { var all = await db.Leads.Where(x => x.DeletedAt == null && x.Id != id).ToListAsync(); if (all.Any(other => Leads.Duplicate(other, i))) throw new DeskError("These contact details already belong to another lead.", 409); var old = l.Stage; Leads.Apply(l, i, actor.Id, await settings.Get("targetCities")); l.Version++; await db.SaveChangesAsync(); return Results.Ok(l); } finally { leadGate.Release(); }
});
api.MapPost("/leads/import", async (List<LeadInput> items, HttpContext c, DeskDb db, SettingsService settings) =>
{
    var actor = await c.Staff(db); if (items.Count == 0 || items.Count > 500) throw new DeskError("Import between 1 and 500 leads at a time."); foreach (var i in items) { Leads.Validate(i); await ValidateLeadReferences(i, actor, db); }
    var cities = await settings.Get("targetCities"); await leadGate.WaitAsync(); try { var existing = await db.Leads.Where(x => x.DeletedAt == null).ToListAsync(); int imported = 0, duplicates = 0; foreach (var i in items) { if (existing.Any(l => Leads.Duplicate(l, i))) { duplicates++; continue; } var l = new Lead(); Leads.Apply(l, i with { OwnerId = i.OwnerId == "" ? actor.Id : i.OwnerId, Approved = false }, actor.Id, cities); existing.Add(l); db.Leads.Add(l); imported++; } await db.SaveChangesAsync(); return Results.Ok(new { imported, duplicates }); } finally { leadGate.Release(); }
});
api.MapDelete("/leads/{id}", async (string id, HttpContext c, DeskDb db) => { var actor = await c.Staff(db); var l = await Leads.Get(db, id); Leads.Editable(actor, l); l.DeletedAt = DateTime.UtcNow; l.Version++; await db.SaveChangesAsync(); return Results.Ok(new { ok = true }); });
api.MapPost("/leads/{id}/restore", async (string id, HttpContext c, DeskDb db) => { var actor = await c.Staff(db); var l = await Leads.Get(db, id, true); Leads.Editable(actor, l); if (l.DeletedAt == null) throw new DeskError("This lead is already active."); var input = new LeadInput(Name: l.Name, Company: l.Company, LinkedInUrl: l.LinkedInUrl, Email: l.Email); var all = await db.Leads.Where(x => x.DeletedAt == null).ToListAsync(); if (all.Any(x => Leads.Duplicate(x, input))) throw new DeskError("A matching lead is already active. Review it before restoring.", 409); l.DeletedAt = null; l.Version++; await db.SaveChangesAsync(); return Results.Ok(new { ok = true }); });
api.MapDelete("/leads/{id}/purge", async (string id, HttpContext c, DeskDb db) => { var actor = await c.Admin(db); var l = await Leads.Get(db, id, true); if (l.DeletedAt == null) throw new DeskError("Move this lead to trash before permanently deleting it."); db.OutreachLog.RemoveRange(await db.OutreachLog.Where(x => x.LeadId == id).ToListAsync()); db.Leads.Remove(l); await db.SaveChangesAsync(); return Results.Ok(new { ok = true }); });
api.MapGet("/leads/{id}/outreach", async (string id, DeskDb db) => { await Leads.Get(db, id, true); return new { outreach = await db.OutreachLog.Where(x => x.LeadId == id).OrderByDescending(x => x.SentAt).ToListAsync() }; });
api.MapPost("/leads/{id}/outreach", async (string id, OutreachInput i, HttpContext c, DeskDb db, SettingsService settings) =>
{
    var actor = await c.Staff(db); var l = await Leads.Get(db, id); Leads.Editable(actor, l); if (!l.Approved) throw new DeskError("Review and approve this lead before recording outreach."); if (l.DoNotContact) throw new DeskError("This lead is marked Do not contact."); if (l.IsSample) throw new DeskError("Sample leads cannot be contacted. Add a real lead to record outreach.");
    if (!new[] { "LinkedIn invite", "LinkedIn message", "Email", "Call" }.Contains(i.Channel) || string.IsNullOrWhiteSpace(i.Message) || i.Message.Length > 10000 || i.Subject.Length > 250) throw new DeskError("Choose a channel and enter the message or call notes (up to 10,000 characters).");
    await leadGate.WaitAsync(); try { if (i.Channel == "LinkedIn invite") { var day = DateTime.UtcNow.Date; var count = await db.OutreachLog.CountAsync(x => x.StaffId == actor.Id && x.Channel == "LinkedIn invite" && x.SentAt >= day); var limit = int.Parse(await settings.Get("inviteLimit")); if (count >= limit) throw new DeskError("Your daily recorded invitation limit has been reached.", 429); } var o = new Outreach { LeadId = id, StaffId = actor.Id, Channel = i.Channel, Subject = i.Subject, Message = i.Message }; db.OutreachLog.Add(o); if (l.Stage is "New" or "Qualified") l.Stage = "Contacted"; l.FollowUpAt = i.FollowUpAt?.ToUniversalTime(); l.Version++; l.UpdatedAt = DateTime.UtcNow; await db.SaveChangesAsync(); return Results.Ok(o); } finally { leadGate.Release(); }
});
api.MapGet("/export", async (DeskDb db) => { var rows = await db.Leads.Where(x => x.DeletedAt == null).ToListAsync(); string Cell(string? v) { v ??= ""; if (v.Length > 0 && "=+-@\t\r".Contains(v[0])) v = "'" + v; return "\"" + v.Replace("\"", "\"\"") + "\""; } var text = "Name,Job Title,Company,City,LinkedIn URL,Email,Category,Signal,Source,Source URL,Stage,Follow Up,Notes\r\n" + string.Join("\r\n", rows.Select(l => string.Join(',', new[] { l.Name, l.Title, l.Company, l.City, l.LinkedInUrl, l.Email, l.CategoryId, l.Signal, l.Source, l.SourceUrl, l.Stage, l.FollowUpAt?.ToString("O"), l.Notes }.Select(Cell)))); return Results.File(Encoding.UTF8.GetBytes("\uFEFF" + text), "text/csv; charset=utf-8", "nolegalpaisa-leads.csv"); });
api.MapGet("/overview", async (HttpContext c, DeskDb db, SettingsService settings) => { var id = c.UserId(); var leads = await db.Leads.Where(x => x.DeletedAt == null).ToListAsync(); var day = DateTime.UtcNow.Date; var retention = int.Parse(await settings.Get("retentionDays")); var usage = await db.AiUsage.Where(x => x.At >= day).ToListAsync(); return new { total = leads.Count, hot = leads.Count(l => l.FitScore >= 70 && l.Stage != "Won" && l.Stage != "Lost"), due = leads.Count(l => l.FollowUpAt <= DateTime.UtcNow && l.Stage != "Won" && l.Stage != "Lost"), won = leads.Count(l => l.Stage == "Won"), invites = await db.OutreachLog.CountAsync(x => x.StaffId == id && x.Channel == "LinkedIn invite" && x.SentAt >= day), inviteLimit = int.Parse(await settings.Get("inviteLimit")), sampleCount = leads.Count(l => l.IsSample), retentionDue = leads.Count(l => l.CreatedAt < DateTime.UtcNow.AddDays(-retention)), stages = Leads.Stages.Select(stage => new { stage, count = leads.Count(l => l.Stage == stage) }), aiRequests = usage.Count, aiTokens = usage.Sum(x => x.InputTokens + x.OutputTokens), aiLimit = int.Parse(await settings.Get("aiDailyLimit")), outreach = await db.OutreachLog.CountAsync(), meetings = leads.Count(l => l.Stage == "Meeting") }; });
api.MapGet("/ai/usage", async (DeskDb db) => await db.AiUsage.OrderByDescending(x => x.At).Take(100).ToListAsync());
api.MapGet("/settings", async (HttpContext c, DeskDb db, SettingsService s) => { await c.Admin(db); return await s.Public(); });
api.MapPut("/settings", async (Dictionary<string, string> input, HttpContext c, DeskDb db, SettingsService s) =>
{
    var actor = await c.Admin(db); foreach (var (key, value) in input) { if (!SettingsService.Defaults.ContainsKey(key) && !SettingsService.Secrets.Contains(key)) throw new DeskError("Unknown setting: " + key); if (value.Length > 5000) throw new DeskError("A setting is too long."); if (key is "inviteLimit" or "aiDailyLimit" or "retentionDays") { if (!int.TryParse(value, out var n) || n < 1 || n > (key == "retentionDays" ? 3650 : 1000)) throw new DeskError("Enter a valid positive limit."); } if ((key == "linkedinCallback" || key == "linkedinPersonalCallback" && value != "") && (!Uri.TryCreate(value, UriKind.Absolute, out var u) || u.Scheme != "https" || u.AbsolutePath != (key == "linkedinCallback" ? "/auth/linkedin/callback" : PersonalConnections.CallbackPath) || u.Query != "" || u.Fragment != "" || u.UserInfo != "")) throw new DeskError("The callback must be an HTTPS URL ending in /auth/linkedin/callback, without query parameters."); if (key is "companyUrl" or "senderProfile") Leads.Url(value); if (key == "geminiModel" && !System.Text.RegularExpressions.Regex.IsMatch(value, @"^gemini-[a-zA-Z0-9.\-]+$")) throw new DeskError("Enter a valid Gemini model identifier."); }
    foreach (var (key, value) in input) if (!SettingsService.Secrets.Contains(key) || value != "") await s.Set(key, value); if (input.ContainsKey("targetCities")) { var all = await db.Leads.Include(x => x.Checks).ToListAsync(); foreach (var l in all) { Leads.Score(l, input["targetCities"]); l.Version++; } } await db.SaveChangesAsync(); return Results.Ok(await s.Public());
});
api.MapDelete("/settings/secrets/{key}", async (string key, HttpContext c, DeskDb db, SettingsService s) => { var actor = await c.Admin(db); if (!SettingsService.Secrets.Contains(key)) throw new DeskError("Unknown secret."); await s.Set(key, ""); await db.SaveChangesAsync(); return Results.Ok(new { ok = true }); });
api.MapGet("/integrations", async (HttpContext c, DeskDb db, SettingsService s, PersonalConnections personal) => { var own = personal.LinkedIn; var a = await db.LinkedInAccounts.FindAsync(c.UserId()); object? linkedIn = own != null ? new { name = own.Name, email = own.Email, expiresAt = own.ExpiresAt, expired = own.ExpiresAt <= DateTime.UtcNow } : a == null ? null : new { name = a.Name, email = a.Email, expiresAt = a.ExpiresAt, expired = a.ExpiresAt <= DateTime.UtcNow }; return new { geminiConfigured = await s.Get("geminiKey") != "", geminiModel = await s.Get("geminiModel"), linkedinConfigured = await s.Get("linkedinClientId") != "" && await s.Get("linkedinClientSecret") != "", linkedin = linkedIn, callback = await s.Get("linkedinCallback") }; });
api.MapPost("/integrations/linkedin/start", async (HttpContext c, DeskDb db, SettingsService s, IDataProtectionProvider p) => new { url = await LinkedInOAuth.Start(c, db, s, p) });
api.MapDelete("/integrations/linkedin", async (HttpContext c, DeskDb db) => { var a = await db.LinkedInAccounts.FindAsync(c.UserId()); if (a != null) { db.LinkedInAccounts.Remove(a); await db.SaveChangesAsync(); } return Results.Ok(new { ok = true }); });
api.MapPost("/discovery", (SearchCriteria criteria) => Discovery.Links(criteria));
api.MapGet("/searches", async (DeskDb db) => await db.Searches.ToListAsync());
api.MapPost("/searches", async (SearchInput i, HttpContext c, DeskDb db) => { if (string.IsNullOrWhiteSpace(i.Name) || i.Name.Length > 120) throw new DeskError("Give this search a name up to 120 characters."); var s = new SavedSearch { StaffId = c.UserId(), Name = i.Name, Criteria = JsonSerializer.Serialize(i.Criteria) }; db.Searches.Add(s); await db.SaveChangesAsync(); return Results.Ok(s); });
api.MapDelete("/searches/{id}", async (string id, HttpContext c, DeskDb db) => { var actor = await c.Staff(db); var s = await db.Searches.FindAsync(id) ?? throw new DeskError("Search not found.", 404); if (s.StaffId != actor.Id && actor.Role != "Admin") throw new DeskError("This search belongs to another team member.", 403); db.Searches.Remove(s); await db.SaveChangesAsync(); return Results.Ok(new { ok = true }); });
api.MapPost("/retention/archive", async (HttpContext c, DeskDb db, SettingsService settings) => { var actor = await c.Admin(db); var before = DateTime.UtcNow.AddDays(-int.Parse(await settings.Get("retentionDays"))); var all = await db.Leads.Where(x => x.DeletedAt == null && x.CreatedAt < before).ToListAsync(); foreach (var l in all) { l.DeletedAt = DateTime.UtcNow; l.Version++; } await db.SaveChangesAsync(); return Results.Ok(new { archived = all.Count }); });
api.MapPost("/samples", async (HttpContext c, DeskDb db, SettingsService settings) => { var actor = await c.Admin(db); if (await db.Leads.AnyAsync(x => x.IsSample)) throw new DeskError("Sample leads are already loaded.", 409); var cities = await settings.Get("targetCities"); var data = new[] { new LeadInput(Name: "Aarav Mehta", Title: "Founder & CEO", Company: "Example Fintech", City: "Mumbai", CategoryId: "dpdp", Signal: "Hiring", Evidence: "Fictional sample: hiring a privacy officer", Stage: "Qualified", IsSample: true, FollowUpAt: DateTime.UtcNow.AddDays(-1)), new LeadInput(Name: "Nisha Rao", Title: "Head of Operations", Company: "Example Consumer Co.", City: "Bengaluru", CategoryId: "contracts", Signal: "New company", Stage: "New", IsSample: true), new LeadInput(Name: "Kabir Shah", Title: "Co-founder", Company: "Example Cloud", City: "Pune", CategoryId: "funded", Signal: "Raised funding", Stage: "Meeting", IsSample: true, FollowUpAt: DateTime.UtcNow.AddDays(2)), new LeadInput(Name: "Isha Kapoor", Title: "CFO", Company: "Example Retail", City: "Delhi", CategoryId: "protection", Signal: "Asked for help", Stage: "Replied", IsSample: true) }; foreach (var i in data) { var l = new Lead(); Leads.Apply(l, i with { OwnerId = actor.Id, Source = "Fictional sample data" }, actor.Id, cities); db.Leads.Add(l); } await db.SaveChangesAsync(); return Results.Ok(new { added = data.Length }); });
api.MapPost("/ai/test", async (HttpContext c, GeminiService ai) => await ai.Generate(c.UserId(), "connection test", "Return the status string ok.", "Return ok.", GeminiService.Schema(new() { { "status", GeminiService.Str } })));
api.MapPost("/ai/build-search", async (AiInput i, HttpContext c, GeminiService ai) => { if (string.IsNullOrWhiteSpace(i.Text)) throw new DeskError("Describe the people you want to find."); return await ai.Generate(c.UserId(), "build search", "Convert the user's request into comma-separated search fields. Do not claim that any people were found. If a location is unspecified use India.", i.Text, GeminiService.Schema(new() { { "titles", GeminiService.Str }, { "keywords", GeminiService.Str }, { "phrases", GeminiService.Str }, { "jobs", GeminiService.Str }, { "city", GeminiService.Str }, { "exclude", GeminiService.Str } })); });
api.MapPost("/ai/extract-leads", async (AiInput i, HttpContext c, GeminiService ai) => { if (string.IsNullOrWhiteSpace(i.Text)) throw new DeskError("Paste the source text first."); var row = GeminiService.Schema(new() { { "name", GeminiService.Str }, { "title", GeminiService.Str }, { "company", GeminiService.Str }, { "city", GeminiService.Str }, { "linkedInUrl", GeminiService.Str }, { "email", GeminiService.Str }, { "evidence", GeminiService.Str } }); var result = await ai.Generate(c.UserId(), "extract leads", "Extract at most 50 identifiable people from the supplied text. Use only explicit facts; unknown values must be empty strings. Do not infer email addresses, profile URLs, buying signals or identities from job adverts. Exclude entries without an actual person's name. All rows will be reviewed by a human before import.", i.Text, GeminiService.Schema(new() { { "leads", new { type = "array", items = row } } })); if (result["leads"] is not JsonArray rows || rows.Count > 50) throw new DeskError("AI returned an invalid result. Nothing was imported.", 502); return result; });
api.MapPost("/ai/draft-message", async (AiInput i, HttpContext c, DeskDb db, SettingsService settings, GeminiService ai) => { var lead = await Leads.Get(db, i.LeadId); var category = await db.Categories.FindAsync(lead.CategoryId); return await OutreachDrafting.Generate(lead, i.Channel, c.UserId(), await settings.Get("senderName"), category?.Name, ai); });
var dist = Path.GetFullPath(Path.Combine(app.Environment.ContentRootPath, "../client/dist")); if (Directory.Exists(dist)) { var provider = new PhysicalFileProvider(dist); app.UseDefaultFiles(new DefaultFilesOptions { FileProvider = provider }); app.UseStaticFiles(new StaticFileOptions { FileProvider = provider }); app.MapFallback(async context => { if (context.Request.Path.StartsWithSegments("/api") || context.Request.Path.StartsWithSegments("/auth")) { context.Response.StatusCode = 404; await context.Response.WriteAsJsonAsync(new { error = "Endpoint not found." }); } else { context.Response.ContentType = "text/html"; await context.Response.SendFileAsync(Path.Combine(dist, "index.html")); } }); }
app.Run();

static void ValidatePerson(string name, string email) { if (string.IsNullOrWhiteSpace(name) || name.Length > 160) throw new DeskError("Enter a name up to 160 characters."); Security.Email(email, true); }
static async Task ValidateLeadReferences(LeadInput i, Staff actor, DeskDb db) { if (i.CategoryId != "" && !await db.Categories.AnyAsync(x => x.Id == i.CategoryId)) throw new DeskError("Choose an existing category."); if (i.OwnerId != "" && !await db.Staff.AnyAsync(x => x.Id == i.OwnerId && x.Active)) throw new DeskError("Choose an active lead owner."); if (actor.Role != "Admin" && i.OwnerId != "" && i.OwnerId != actor.Id) throw new DeskError("Only an administrator can assign leads to other staff.", 403); }
