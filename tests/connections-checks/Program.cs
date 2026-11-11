using LeadDesk;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using System.Net;
using System.Text.Json;

int passed = 0;
void Assert(bool value) { if (!value) throw new Exception("Assertion failed"); }
async Task Check(string name, Func<Task> run) { await run(); passed++; Console.WriteLine("PASS " + name); }
async Task Reject(Func<Task> run) { try { await run(); } catch (DeskError) { return; } throw new Exception("Expected validation failure"); }
DefaultHttpContext Browser(string? cookie = null) {
    var c = new DefaultHttpContext(); c.Request.Scheme = "https"; c.Request.Host = new HostString("visitor-demo.trycloudflare.com");
    if (cookie != null) c.Request.Headers.Cookie = cookie; return c;
}
string Jar(HttpContext c) => string.Join("; ", c.Response.Headers.SetCookie.Select(v => v!.Split(';')[0]));
var protection = new EphemeralDataProtectionProvider();
PersonalConnections Personal(DefaultHttpContext c) => new(new FixedAccessor { HttpContext = c }, protection);
using var connection = new SqliteConnection("Data Source=:memory:"); connection.Open();
using var db = new DeskDb(new DbContextOptionsBuilder<DeskDb>().UseSqlite(connection).Options); db.Database.EnsureCreated();
var settings = new SettingsService(db, protection, new ConfigurationBuilder().Build());
var ownerKey = "AIza" + new string('o', 35); var visitorKey = "AIza" + new string('v', 35);
await settings.Set("geminiKey", ownerKey); await settings.Set("linkedinClientId", "public-client-id"); await settings.Set("linkedinClientSecret", "private-app-secret");
await settings.Set("linkedinPersonalCallback", "https://visitor-demo.trycloudflare.com" + PersonalConnections.CallbackPath); await db.SaveChangesAsync();
var network = new Provider();
await Check("workspace Gemini keys are encrypted and never placed in cookie values", async () => {
    using var c = new SqliteConnection("Data Source=:memory:"); c.Open(); using var ownDb = new DeskDb(new DbContextOptionsBuilder<DeskDb>().UseSqlite(c).Options) { IsOwnerWorkspace = false }; ownDb.Database.EnsureCreated();
    var ownSettings = new SettingsService(ownDb, protection, new ConfigurationBuilder().Build()); var browser = Browser(); var personal = Personal(browser);
    await personal.ConnectGemini(visitorKey, new GeminiService(ownDb, ownSettings, network), "visitor", ownSettings, ownDb);
    Assert(await ownSettings.Get("geminiKey") == visitorKey && ownDb.Settings.Single().Value != visitorKey && !Jar(browser).Contains(visitorKey) && await settings.Get("geminiKey") == ownerKey);
});
await Check("tampered and other-workspace identity cookies are rejected", () => {
    var encrypted = protection.CreateProtector("LeadDesk.Personal.v1.LinkedIn").Protect(JsonSerializer.Serialize(new PersonalLinkedIn("test", "Test", "", "token", DateTime.UtcNow.AddHours(1))));
    Assert(Personal(Browser("LeadDesk.Personal.LinkedIn=" + encrypted + "corrupt")).LinkedIn == null);
    var other = new PersonalConnections(new FixedAccessor { HttpContext = Browser("LeadDesk.Personal.LinkedIn=" + encrypted) }, new EphemeralDataProtectionProvider()); Assert(other.LinkedIn == null); return Task.CompletedTask;
});
await Check("Gemini uses the selected workspace key", async () => {
    await new GeminiService(db, settings, network).Generate("owner", "test", "test", "test", GeminiService.Schema(new() { ["message"] = GeminiService.Str })); Assert(network.LastKey == ownerKey);
});
await Check("connecting tests a replacement before saving and preserves the previous key on failure", async () => {
    var browser = Browser(); var personal = Personal(browser); network.Fail = true;
    await Reject(() => personal.ConnectGemini(visitorKey, new GeminiService(db, settings, network), "owner", settings, db)); network.Fail = false;
    Assert(await settings.Get("geminiKey") == ownerKey && browser.Response.Headers.SetCookie.Count == 0);
});
await Check("invalid key input and insecure origins fail before a provider call", async () => {
    var calls = network.Calls; var c = Browser(); c.Request.Scheme = "http";
    await Reject(() => Personal(c).ConnectGemini(visitorKey, new GeminiService(db, settings, network), "owner", settings, db));
    await Reject(() => Personal(Browser()).ConnectGemini("not-a-key", new GeminiService(db, settings, network), "owner", settings, db)); Assert(network.Calls == calls);
});
await Check("public callback origin is validated and owner registration is required", async () => {
    var c = Browser(); c.Request.Headers["X-Lead-Desk-Public-Origin"] = "https://evil.test";
    await Reject(() => Personal(c).StartLinkedIn(settings));
    var wrong = Browser(); wrong.Request.Host = new HostString("new-site.trycloudflare.com"); await Reject(() => Personal(wrong).StartLinkedIn(settings));
});
await Check("LinkedIn sign-in requests identity scopes without exposing app secrets", async () => {
    var c = Browser(); var url = new Uri(await Personal(c).StartLinkedIn(settings)); var query = QueryHelpers.ParseQuery(url.Query);
    Assert(url.Host == "www.linkedin.com" && query["scope"] == "openid profile email" && query["redirect_uri"] == "https://visitor-demo.trycloudflare.com" + PersonalConnections.CallbackPath);
    Assert(!url.ToString().Contains("private-app-secret") && !string.IsNullOrEmpty(Jar(c)));
});
await Check("missing, mismatched and expired OAuth state cannot connect another browser", async () => {
    var start = Browser(); var url = new Uri(await Personal(start).StartLinkedIn(settings)); var nonce = QueryHelpers.ParseQuery(url.Query)["state"].ToString(); var calls = network.Calls;
    var b = Browser(); b.Request.QueryString = new QueryString("?state=" + nonce + "&code=code"); await Reject(() => Personal(b).FinishLinkedIn(settings, network));
    var wrong = Browser(Jar(start)); wrong.Request.QueryString = new QueryString("?state=wrong&code=code"); await Reject(() => Personal(wrong).FinishLinkedIn(settings, network));
    var expired = protection.CreateProtector("LeadDesk.Personal.v1.State").Protect(JsonSerializer.Serialize(new PersonalOAuthState(nonce, "https://visitor-demo.trycloudflare.com" + PersonalConnections.CallbackPath, DateTime.UtcNow.AddMinutes(-1))));
    var old = Browser("LeadDesk.Personal.State=" + expired); old.Request.QueryString = new QueryString("?state=" + nonce + "&code=code"); await Reject(() => Personal(old).FinishLinkedIn(settings, network)); Assert(network.Calls == calls);
});
await Check("LinkedIn callback stores only a private encrypted account and handles chunked tokens", async () => {
    db.LinkedInAccounts.Add(new LinkedInAccount { StaffId = "owner", Name = "Original owner", Sub = "owner-sub", ProtectedToken = "owner-protected-token", ExpiresAt = DateTime.UtcNow.AddDays(10) }); await db.SaveChangesAsync();
    var start = Browser(); var url = new Uri(await Personal(start).StartLinkedIn(settings)); var nonce = QueryHelpers.ParseQuery(url.Query)["state"].ToString();
    var callback = Browser(Jar(start)); callback.Request.QueryString = new QueryString("?state=" + nonce + "&code=test-code");
    await Personal(callback).FinishLinkedIn(settings, network); var encrypted = Jar(callback);
    Assert(!encrypted.Contains(network.Token) && callback.Response.Headers.SetCookie.Count > 2);
    var account = Personal(Browser(encrypted)).LinkedIn; Assert(account?.Name == "Visitor Person" && account.Token == network.Token && Personal(Browser()).LinkedIn == null);
    Assert(db.LinkedInAccounts.Single().Name == "Original owner" && network.TokenRequest.Contains("private-app-secret"));
    var publicStatus = JsonSerializer.Serialize(await Personal(Browser(encrypted)).Status(settings)); Assert(!publicStatus.Contains(network.Token) && !publicStatus.Contains("private-app-secret") && !publicStatus.Contains(ownerKey));
});
await Check("disconnect clears only personal cookies", async () => {
    var c = Browser(); Personal(c).Clear("Gemini"); Personal(c).Clear("LinkedIn");
    Assert(c.Response.Headers.SetCookie.All(v => v!.StartsWith("LeadDesk.Personal.")) && await settings.Get("geminiKey") == ownerKey && db.LinkedInAccounts.Single().Name == "Original owner");
});
Console.WriteLine($"{passed} private connection checks passed; no external provider calls.");

sealed class Provider : HttpMessageHandler, IHttpClientFactory
{
    public string LastKey = "", TokenRequest = "";
    public string Token = new('t', 5000);
    public bool Fail;
    public int Calls;
    public HttpClient CreateClient(string name) => new(this, false);
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Calls++;
        if (Fail) return new(HttpStatusCode.BadRequest) { Content = new StringContent("provider rejected key") };
        if (request.RequestUri!.Host == "generativelanguage.googleapis.com") { LastKey = request.Headers.GetValues("x-goog-api-key").Single(); return Json(new { candidates = new[] { new { finishReason = "STOP", content = new { parts = new[] { new { text = "{\"message\":\"Connected\"}" } } } } } }); }
        if (request.RequestUri.AbsolutePath.EndsWith("accessToken")) { TokenRequest = await request.Content!.ReadAsStringAsync(cancellationToken); return Json(new { access_token = Token, expires_in = 3600 }); }
        AssertHost(request.RequestUri.Host); return Json(new { sub = "visitor-sub", name = "Visitor Person", email = "visitor@example.test" });
    }
    static void AssertHost(string host) { if (host != "api.linkedin.com") throw new Exception("Unexpected destination"); }
    static HttpResponseMessage Json(object value) => new(HttpStatusCode.OK) { Content = new StringContent(JsonSerializer.Serialize(value)) };
}

sealed class FixedAccessor : IHttpContextAccessor { public HttpContext? HttpContext { get; set; } }
