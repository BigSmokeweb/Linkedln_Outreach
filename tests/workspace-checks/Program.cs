using LeadDesk;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

if (args.FirstOrDefault() == "mint-fixtures")
{
    // Only disposable API-test key directories may be used by this fixture helper.
    var directory = Path.GetFullPath(args[1]);
    if (!directory.Contains(Path.DirectorySeparatorChar + "artifacts" + Path.DirectorySeparatorChar + "api-test-", StringComparison.OrdinalIgnoreCase) || Path.GetFileName(directory) != "keys") throw new Exception("Disposable test directory required");
    var provider = DataProtectionProvider.Create(new DirectoryInfo(directory), b => b.SetApplicationName("NoLegalPaisa.LeadDesk"));
    string Cookie(string subject) => "LeadDesk.Personal.LinkedIn=" + provider.CreateProtector("LeadDesk.Personal.v1.LinkedIn").Protect(JsonSerializer.Serialize(new PersonalLinkedIn(subject, subject, subject + "@example.test", "test-token", DateTime.UtcNow.AddHours(1), SessionId: Guid.NewGuid().ToString())));
    Console.WriteLine(JsonSerializer.Serialize(new { alice = Cookie("alice"), bob = Cookie("bob") })); return;
}
int passed = 0;
void Assert(bool value) { if (!value) throw new Exception("Assertion failed"); }
async Task Check(string name, Func<Task> run) { await run(); passed++; Console.WriteLine("PASS " + name); }
async Task Reject(Func<Task> run) { try { await run(); } catch (DeskError) { return; } throw new Exception("Expected rejection"); }
var directoryRoot = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "lead-desk-workspace-" + Guid.NewGuid())); Directory.CreateDirectory(directoryRoot);
var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Database:ConnectionString"] = "Data Source=" + Path.Combine(directoryRoot, "owner.db"), ["DataDirectory"] = directoryRoot, ["Secrets:geminiKey"] = "owner-config-key" }).Build();
var protection = new EphemeralDataProtectionProvider();
var host = new WorkspaceHost(config); await host.Initialize();
var rootProvider = new RootSettings(host, protection, config);
PersonalLinkedIn Identity(string id, string email = "") => new(id, id, email, "test-token", DateTime.UtcNow.AddHours(1));
string Session(PersonalLinkedIn person) => "LeadDesk.Personal.LinkedIn=" + protection.CreateProtector("LeadDesk.Personal.v1.LinkedIn").Protect(JsonSerializer.Serialize(person));
DefaultHttpContext Browser(string? cookie = null, bool publicRequest = true)
{
    var c = new DefaultHttpContext(); c.Request.Scheme = "https"; c.Request.Host = new("localhost"); c.Connection.RemoteIpAddress = IPAddress.Loopback;
    if (publicRequest) c.Request.Headers["X-Lead-Desk-Public-Origin"] = "https://workspace-demo.trycloudflare.com";
    if (cookie != null) c.Request.Headers.Cookie = cookie; return c;
}
WorkspaceAccess Access(DefaultHttpContext c) { var accessor = new FixedAccessor { HttpContext = c }; return new(host, new PersonalConnections(accessor, protection), rootProvider, accessor); }
try
{
    await using (var root = host.Root())
    {
        root.LinkedInAccounts.Add(new() { StaffId = host.OwnerId, Sub = "original-owner", Name = "Original Owner", ProtectedToken = "original-token", ExpiresAt = DateTime.UtcNow.AddDays(10) });
        root.Leads.Add(new() { Id = "legacy-lead", Name = "Existing lead", OwnerId = host.OwnerId });
        var settings = new SettingsService(root, protection, config); await settings.Set("geminiKey", "owner-key"); await settings.Set("linkedinClientId", "client"); await root.SaveChangesAsync();
    }
    var alice = await host.ForIdentity(Identity("alice"), "client"); var bob = await host.ForIdentity(Identity("bob"), "client");
    await Check("existing owner retains the original database and lead ownership", async () => { var owner = await host.ForIdentity(Identity("original-owner"), "client"); await using var db = host.Open(owner); Assert(owner.IsOwner && owner.OwnerId == host.OwnerId && (await db.Leads.SingleAsync()).Id == "legacy-lead"); });
    await Check("new identities start empty and different devices return to the same workspace", async () => { await using var a = host.Open(alice); await using var b = host.Open(bob); Assert(!alice.IsOwner && alice.Key != bob.Key && !await a.Leads.AnyAsync() && !await b.Leads.AnyAsync() && await a.Categories.CountAsync() == 65); var again = await host.ForIdentity(Identity("alice", "new-device@example.test"), "client"); Assert(again.Key == alice.Key && again.OwnerId == alice.OwnerId); });
    await Check("identical subjects from different developer apps cannot claim owner or other app workspaces", async () => { var sameSubject = await host.ForIdentity(Identity("original-owner"), "different-app"); var appAlice = await host.ForIdentity(Identity("alice"), "different-app"); Assert(!sameSubject.IsOwner && sameSubject.Key != host.OwnerKey && appAlice.Key != alice.Key); });
    await Check("email collisions cannot claim the owner workspace", async () => { var different = await host.ForIdentity(Identity("different-subject", "owner@example.test"), "client"); Assert(!different.IsOwner && different.Key != host.OwnerKey); });
    await Check("private workspaces do not inherit root or configured Gemini secrets", async () => { await using var a = host.Open(alice); await using var b = host.Open(bob); var settingsA = new SettingsService(a, protection, config); var settingsB = new SettingsService(b, protection, config); Assert(await settingsA.Get("geminiKey") == "" && await settingsB.Get("geminiKey") == ""); await settingsA.Set("geminiKey", "alice-private-key"); await a.SaveChangesAsync(); Assert((await a.Settings.FindAsync("geminiKey"))!.Value != "alice-private-key" && await settingsA.Get("geminiKey") == "alice-private-key" && await settingsB.Get("geminiKey") == ""); await using var root = host.Root(); Assert(await new SettingsService(root, protection, config).Get("geminiKey") == "owner-key"); });
    await Check("leads, searches, outreach, custom categories and usage are isolated", async () => { await using var a = host.Open(alice); await using var b = host.Open(bob); a.Leads.Add(new() { Id = "alice-lead", Name = "Alice prospect", OwnerId = alice.OwnerId }); a.Searches.Add(new() { Id = "alice-search", Name = "Alice search", StaffId = alice.OwnerId }); a.OutreachLog.Add(new() { LeadId = "alice-lead", StaffId = alice.OwnerId, Message = "Alice draft" }); a.Categories.Add(new() { Id = "alice-category", Name = "Alice custom" }); a.AiUsage.Add(new() { StaffId = alice.OwnerId, Task = "Alice AI", Status = "success" }); await a.SaveChangesAsync(); Assert(!await b.Leads.AnyAsync() && !await b.Searches.AnyAsync() && !await b.OutreachLog.AnyAsync() && !await b.AiUsage.AnyAsync() && await b.Categories.FindAsync("alice-category") == null); await Reject(() => Leads.Get(b, "alice-lead")); await using var root = host.Root(); Assert(await root.Leads.CountAsync() == 1 && !await root.Searches.AnyAsync()); });
    await Check("anonymous public requests cannot use the local owner console", async () => { var c = Browser(); Assert(!await Access(c).Select(c)); var local = Browser(publicRequest: false); Assert(await Access(local).Select(local) && ((WorkspaceScope)local.Items["WorkspaceScope"]!).LocalConsole); var remote = Browser(publicRequest: false); remote.Connection.RemoteIpAddress = IPAddress.Parse("203.0.113.2"); Assert(!await Access(remote).Select(remote)); });
    await Check("verified subjects select workspaces and tampered or expired sessions fail", async () => { var c = Browser(Session(Identity("alice"))); var access = Access(c); Assert(await access.Select(c) && access.Current.Key == alice.Key); var bad = Browser(Session(Identity("alice")) + "tamper"); Assert(!await Access(bad).Select(bad)); var expired = Browser(Session(Identity("alice") with { ExpiresAt = DateTime.UtcNow.AddMinutes(-1) })); Assert(!await Access(expired).Select(expired)); var otherApp = Browser(Session(Identity("alice") with { ClientId = "other-client" })); var otherAccess = Access(otherApp); Assert(await otherAccess.Select(otherApp) && otherAccess.Current.Key != alice.Key); });
    await using var ad = host.Open(alice); await using var bd = host.Open(bob);
    var ac = new BrowserCaptureService(ad, protection); var bc = new BrowserCaptureService(bd, protection);
    string Code(object value) => JsonSerializer.SerializeToNode(value)!["code"]!.GetValue<string>();
    var codeA = Code(ac.NewCode()); var codeB = Code(bc.NewCode());
    DefaultHttpContext Extension(string token = "") { var c = Browser(); c.Request.Headers.Origin = "chrome-extension://" + new string('a', 32); c.Request.Headers["X-Lead-Desk-Extension"] = new string('a', 32); c.Request.Headers["X-Lead-Desk-Capture"] = token; return c; }
    string Token(object value) => JsonSerializer.SerializeToNode(value)!["token"]!.GetValue<string>();
    var tokenA = Token(await ac.Pair(new(codeA, new string('a', 32)), Extension())); var tokenB = Token(await bc.Pair(new(codeB, new string('a', 32)), Extension()));
    await Check("extension pairing codes and tokens are independently bound to workspaces", async () => { Assert(BrowserCaptureService.WorkspaceForToken(tokenA, host.OwnerKey) == alice.Key && BrowserCaptureService.WorkspaceForToken(tokenB, host.OwnerKey) == bob.Key); await ac.Authorize(Extension(tokenA)); await bc.Authorize(Extension(tokenB)); await Reject(() => bc.Authorize(Extension(bob.Key + tokenA[64..]))); await ac.Revoke(Extension()); await Reject(() => ac.Authorize(Extension(tokenA))); await bc.Authorize(Extension(tokenB)); });
    await Check("untrusted extension workspace IDs cannot create a database", async () => { var key = new string('f', 64); await Reject(() => host.ForExtension(key)); Assert(!Directory.Exists(Path.Combine(directoryRoot, "workspaces", key))); });
    await Check("legacy owner extension credentials remain usable", async () => { await using var root = host.Root(); var token = new string('A', 64); var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token))); root.Settings.Add(new() { Key = "browserCaptureCredential", Value = protection.CreateProtector("LeadDesk.BrowserCapture.v1").Protect(JsonSerializer.Serialize(new CaptureCredential(hash, new string('a', 32), DateTime.UtcNow))) }); await root.SaveChangesAsync(); Assert(BrowserCaptureService.WorkspaceForToken(token, host.OwnerKey) == host.OwnerKey); await new BrowserCaptureService(root, protection).Authorize(Extension(token)); });
    await Check("first desktop LinkedIn sign-in preserves local leads and the existing Gemini key", async () => {
        var desktopDirectory = Path.Combine(directoryRoot, "desktop"); Directory.CreateDirectory(desktopDirectory);
        var desktopConfig = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string,string?> { ["Desktop:Enabled"]="true", ["Database:ConnectionString"]="Data Source="+Path.Combine(desktopDirectory,"desktop.db"), ["DataDirectory"]=desktopDirectory }).Build();
        var desktopHost = new WorkspaceHost(desktopConfig); await desktopHost.Initialize();
        await using(var original = desktopHost.Root()) { original.Leads.Add(new() { Id="desktop-existing", Name="Existing local lead", OwnerId=desktopHost.OwnerId }); var st = new SettingsService(original,protection,desktopConfig); await st.Set("geminiKey","existing-desktop-key"); await original.SaveChangesAsync(); }
        var context = Browser(Session(Identity("desktop-person") with { ClientId="desktop-app" }),publicRequest:false);
        var accessor = new FixedAccessor { HttpContext=context }; var access = new WorkspaceAccess(desktopHost,new PersonalConnections(accessor,protection,desktopConfig),new RootSettings(desktopHost,protection,desktopConfig),accessor);
        Assert(await access.Select(context) && access.Current.IsOwner && access.Current.OwnerId==desktopHost.OwnerId);
        await using(var retained = desktopHost.Open(access.Current)) { Assert((await retained.Leads.SingleAsync()).Id=="desktop-existing" && await new SettingsService(retained,protection,desktopConfig).Get("geminiKey")=="existing-desktop-key"); }
        var other=await desktopHost.ForIdentity(Identity("another-person") with {ClientId="desktop-app"},"desktop-app"); Assert(!other.IsOwner);
    });
    Console.WriteLine($"{passed} private workspace checks passed.");
}
finally { SqliteClear(); if (directoryRoot.StartsWith(Path.GetFullPath(Path.GetTempPath()), StringComparison.OrdinalIgnoreCase)) Directory.Delete(directoryRoot, true); }
static void SqliteClear() => Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
sealed class FixedAccessor : IHttpContextAccessor { public HttpContext? HttpContext { get; set; } }
