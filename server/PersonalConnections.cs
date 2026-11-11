using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.DataProtection;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace LeadDesk;

public record PersonalLinkedIn(string Sub, string Name, string Email, string Token, DateTime ExpiresAt, string ClientId = "", string SessionId = "");
public record PersonalKeyInput(string? Key = "");
public record PersonalOAuthState(string Nonce, string Callback, DateTime ExpiresAt, string ClientId = "", string ClientSecret = "");
public record PersonalAppInput(string? ClientId = "", string? ClientSecret = "");
public record PersonalLinkedInApp(string ClientId, string ClientSecret, string Callback, DateTime ExpiresAt);

// Identity/state cookies contain authenticated ciphertext only. Gemini keys are encrypted
// in the selected workspace database. Keys/tokens never enter JavaScript storage or API responses.
public sealed class PersonalConnections(IHttpContextAccessor accessor, IDataProtectionProvider protection, IConfiguration? config = null)
{
    public const string CallbackPath = "/auth/personal/linkedin/callback";
    const string Prefix = "LeadDesk.Personal.";
    readonly ChunkingCookieManager cookies = new() { ChunkSize = 3800 };
    HttpContext Context => accessor.HttpContext ?? throw new DeskError("Browser context unavailable.", 400);
    IDataProtector Protector(string kind) => protection.CreateProtector("LeadDesk.Personal.v1." + kind);
    public string Origin()
    {
        var forwarded = Context.Request.Headers["X-Lead-Desk-Public-Origin"].ToString();
        if (forwarded != "")
        {
            if (!Uri.TryCreate(forwarded, UriKind.Absolute, out var url) || url.Scheme != "https" || !url.Host.EndsWith(".trycloudflare.com", StringComparison.OrdinalIgnoreCase) || !url.IsDefaultPort || url.AbsolutePath != "/" || url.Query != "" || url.Fragment != "" || url.UserInfo != "") throw new DeskError("Invalid public origin.", 400);
            return url.GetLeftPart(UriPartial.Authority);
        }
        if (!Context.Request.IsHttps) throw new DeskError("Open Lead Desk using HTTPS before connecting private accounts.", 400);
        return "https://" + Context.Request.Host;
    }
    public string Callback => Origin() + CallbackPath;
    T? Read<T>(string kind)
    {
        try
        {
            var encrypted = cookies.GetRequestCookie(Context, Prefix + kind);
            if (string.IsNullOrWhiteSpace(encrypted) || encrypted.Length > 18000) return default;
            return JsonSerializer.Deserialize<T>(Protector(kind).Unprotect(encrypted));
        }
        catch { return default; }
    }
    void Write<T>(string kind, T value, DateTime expires)
    {
        _ = Origin();
        cookies.AppendResponseCookie(Context, Prefix + kind, Protector(kind).Protect(JsonSerializer.Serialize(value)), new CookieOptions { HttpOnly = true, Secure = true, SameSite = SameSiteMode.Lax, Path = "/", Expires = expires, IsEssential = true });
    }
    public void Clear(string kind) => cookies.DeleteCookie(Context, Prefix + kind, new CookieOptions { HttpOnly = true, Secure = true, SameSite = SameSiteMode.Lax, Path = "/" });
    public PersonalLinkedIn? LinkedIn => Read<PersonalLinkedIn>("LinkedIn");
    PersonalLinkedInApp? OwnApp
    {
        get { var app = Read<PersonalLinkedInApp>("App"); return app != null && app.ExpiresAt > DateTime.UtcNow && app.Callback == Callback ? app : null; }
    }
    bool LocalOwnerApp => Context.Request.Headers["X-Lead-Desk-Public-Origin"].Count == 0 &&
        Context.Connection.RemoteIpAddress is System.Net.IPAddress remote && System.Net.IPAddress.IsLoopback(remote) &&
        (Context.Request.Host.Host is "localhost" or "127.0.0.1" or "[::1]");
    public object AppStatus()
    {
        string callback; PersonalLinkedInApp? app;
        try { callback = Callback; app = OwnApp; } catch (DeskError) { callback = ""; app = null; }
        return new { configured = app != null, clientId = app?.ClientId ?? "", callback };
    }
    public bool OwnAppReady { get { try { return OwnApp != null; } catch (DeskError) { return false; } } }
    public void SaveApp(PersonalAppInput input)
    {
        var callback = Callback; var id = (input.ClientId ?? "").Trim(); var secret = (input.ClientSecret ?? "").Trim();
        if (!Regex.IsMatch(id, "^[A-Za-z0-9_-]{5,100}$")) throw new DeskError("Enter the Client ID from your own LinkedIn developer app.");
        var existing = OwnApp;
        if (secret == "" && existing?.ClientId == id) secret = existing.ClientSecret;
        if (secret.Length is < 8 or > 200 || secret.Any(c => c <= ' ' || c > '~')) throw new DeskError("Enter your LinkedIn app's Client Secret.");
        var expires = DateTime.UtcNow.AddDays(30);
        Write("App", new PersonalLinkedInApp(id, secret, callback, expires), expires);
        Clear("State");
    }
    public static string ValidateKey(string? key)
    {
        key = (key ?? "").Trim();
        if (!Regex.IsMatch(key, @"^AIza[A-Za-z0-9_-]{30,100}$")) throw new DeskError("Paste a valid Gemini API key from Google AI Studio.");
        return key;
    }
    public async Task ConnectGemini(string? input, GeminiService ai, string actor, SettingsService settings, DeskDb db)
    {
        // Desktop keys are written to the local encrypted database, never to an HTTP cookie.
        // Only the explicitly enabled, unproxied loopback owner console can use this path.
        var localDesktop = config != null && DesktopHosting.Enabled(config) && LocalOwnerApp &&
            Context.Items["WorkspaceScope"] is WorkspaceScope { LocalConsole: true };
        if (!localDesktop) _ = Origin();
        var key = ValidateKey(input);
        await ai.Generate(actor, "connect personal Gemini", "Return a short connection confirmation.", "Confirm this API key can generate a response.", GeminiService.Schema(new() { ["message"] = GeminiService.Str }), key);
        await settings.Set("geminiKey", key); await db.SaveChangesAsync();
        Clear("Gemini");
    }
    public async Task<object> Status(SettingsService settings, ISettingsReader? app = null)
    {
        app ??= settings;
        var account = LinkedIn;
        string callback;
        try { callback = Callback; } catch (DeskError) { callback = ""; }
        var appConfigured = OwnAppReady;
        var ready = appConfigured || LocalOwnerApp && callback != "" && await app.Get("linkedinClientId") != "" && await app.Get("linkedinClientSecret") != "" && await app.Get("linkedinPersonalCallback") == callback;
        return new { geminiConfigured = await settings.Get("geminiKey") != "", workspaceGeminiAvailable = false, linkedin = account == null ? null : new { account.Name, account.Email, account.ExpiresAt, expired = account.ExpiresAt <= DateTime.UtcNow }, linkedinReady = ready, callback, appConfigured };
    }
    public async Task<string> StartLinkedIn(ISettingsReader settings)
    {
        var callback = Callback;
        var own = OwnApp;
        var id = own?.ClientId ?? (LocalOwnerApp ? await settings.Get("linkedinClientId") : "");
        if (id == "" || own == null && (!LocalOwnerApp || await settings.Get("linkedinClientSecret") == "" || await settings.Get("linkedinPersonalCallback") != callback)) throw new DeskError("Add your own LinkedIn developer app and register the callback shown on the sign-in page first.", 503);
        var state = new PersonalOAuthState(Convert.ToHexString(RandomNumberGenerator.GetBytes(32)), callback, DateTime.UtcNow.AddMinutes(10), own?.ClientId ?? "", own?.ClientSecret ?? "");
        Write("State", state, state.ExpiresAt);
        return "https://www.linkedin.com/oauth/v2/authorization?response_type=code&client_id=" + Uri.EscapeDataString(id) + "&redirect_uri=" + Uri.EscapeDataString(callback) + "&scope=openid%20profile%20email&state=" + state.Nonce;
    }
    public async Task<IResult> FinishLinkedIn(ISettingsReader settings, IHttpClientFactory factory)
    {
        var state = Read<PersonalOAuthState>("State");
        Clear("State");
        if (state == null || state.ExpiresAt <= DateTime.UtcNow || state.Callback != Callback || state.Nonce != Context.Request.Query["state"].ToString()) throw new DeskError("LinkedIn sign-in expired or the browser state is missing. Start again in Settings.");
        if (Context.Request.Query.ContainsKey("error")) return Results.Redirect("/?personalLinkedin=cancelled#settings");
        var own = OwnApp;
        if (state.ClientId != "" ? own == null || own.ClientId != state.ClientId || own.ClientSecret != state.ClientSecret : !LocalOwnerApp) throw new DeskError("Your LinkedIn app setup changed or expired. Start sign-in again.");
        var clientId = state.ClientId != "" ? state.ClientId : await settings.Get("linkedinClientId");
        var clientSecret = state.ClientId != "" ? state.ClientSecret : await settings.Get("linkedinClientSecret");
        var code = Context.Request.Query["code"].ToString();
        if (string.IsNullOrWhiteSpace(code) || code.Length > 5000) throw new DeskError("LinkedIn did not return a valid authorization code.");
        using var client = factory.CreateClient(); client.Timeout = TimeSpan.FromSeconds(30);
        using var response = await client.PostAsync("https://www.linkedin.com/oauth/v2/accessToken", new FormUrlEncodedContent(new Dictionary<string, string> { ["grant_type"] = "authorization_code", ["code"] = code, ["client_id"] = clientId, ["client_secret"] = clientSecret, ["redirect_uri"] = state.Callback }));
        if (!response.IsSuccessStatusCode) throw new DeskError("LinkedIn sign-in could not finish. Check the developer app's callback and approved OpenID Connect product.", 502);
        var token = JsonNode.Parse(await response.Content.ReadAsStringAsync());
        var bearer = token?["access_token"]?.GetValue<string>() ?? "";
        var seconds = token?["expires_in"]?.GetValue<int>() ?? 0;
        if (bearer.Length is < 1 or > 6000 || seconds <= 0) throw new DeskError("LinkedIn returned an invalid token.", 502);
        using var profileRequest = new HttpRequestMessage(HttpMethod.Get, "https://api.linkedin.com/v2/userinfo"); profileRequest.Headers.Authorization = new("Bearer", bearer);
        using var profileResponse = await client.SendAsync(profileRequest);
        if (!profileResponse.IsSuccessStatusCode) throw new DeskError("LinkedIn could not verify your account identity.", 502);
        var profile = JsonNode.Parse(await profileResponse.Content.ReadAsStringAsync());
        var sub = profile?["sub"]?.GetValue<string>() ?? "";
        var name = profile?["name"]?.GetValue<string>() ?? "LinkedIn member";
        var email = profile?["email"]?.GetValue<string>() ?? "";
        if (sub.Length is < 1 or > 500 || name.Length > 200 || email.Length > 254) throw new DeskError("LinkedIn returned an invalid identity.", 502);
        var expires = DateTime.UtcNow.AddSeconds(Math.Min(seconds, 60 * 60 * 24 * 30));
        if (LinkedIn?.Sub != sub || LinkedIn?.ClientId != clientId) Clear("Gemini");
        Write("LinkedIn", new PersonalLinkedIn(sub, name, email, bearer, expires, clientId, Convert.ToHexString(RandomNumberGenerator.GetBytes(24))), expires);
        return Results.Redirect("/?personalLinkedin=connected#settings");
    }
}
