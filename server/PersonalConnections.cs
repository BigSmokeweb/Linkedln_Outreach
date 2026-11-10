using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.DataProtection;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace LeadDesk;

public record PersonalLinkedIn(string Sub, string Name, string Email, string Token, DateTime ExpiresAt);
public record PersonalKeyInput(string? Key = "");
public record PersonalOAuthState(string Nonce, string Callback, DateTime ExpiresAt);

// These cookies contain authenticated ciphertext only. Keys/tokens never enter shared settings,
// JavaScript storage, API responses or URLs, and another browser cannot read this browser's cookies.
public sealed class PersonalConnections(IHttpContextAccessor accessor, IDataProtectionProvider protection)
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
    sealed record KeyCookie(string Key, DateTime ExpiresAt);
    public string? GeminiKey { get { var value = Read<KeyCookie>("Gemini"); return value != null && value.ExpiresAt > DateTime.UtcNow ? value.Key : null; } }
    public PersonalLinkedIn? LinkedIn => Read<PersonalLinkedIn>("LinkedIn");
    public void SaveGemini(string key) => Write("Gemini", new KeyCookie(key, DateTime.UtcNow.AddDays(30)), DateTime.UtcNow.AddDays(30));
    public static string ValidateKey(string? key)
    {
        key = (key ?? "").Trim();
        if (!Regex.IsMatch(key, @"^AIza[A-Za-z0-9_-]{30,100}$")) throw new DeskError("Paste a valid Gemini API key from Google AI Studio.");
        return key;
    }
    public async Task ConnectGemini(string? input, GeminiService ai, string actor)
    {
        _ = Origin();
        var key = ValidateKey(input);
        await ai.Generate(actor, "connect personal Gemini", "Return a short connection confirmation.", "Confirm this API key can generate a response.", GeminiService.Schema(new() { ["message"] = GeminiService.Str }), key);
        SaveGemini(key);
    }
    public async Task<object> Status(SettingsService settings)
    {
        var account = LinkedIn;
        string callback;
        try { callback = Callback; } catch (DeskError) { callback = ""; }
        var appConfigured = await settings.Get("linkedinClientId") != "" && await settings.Get("linkedinClientSecret") != "";
        return new { geminiConfigured = GeminiKey != null, workspaceGeminiAvailable = await settings.Get("geminiKey") != "", linkedin = account == null ? null : new { account.Name, account.Email, account.ExpiresAt, expired = account.ExpiresAt <= DateTime.UtcNow }, linkedinReady = appConfigured && callback != "" && await settings.Get("linkedinPersonalCallback") == callback, callback, appConfigured };
    }
    public async Task<string> StartLinkedIn(SettingsService settings)
    {
        var callback = Callback;
        var id = await settings.Get("linkedinClientId");
        if (id == "" || await settings.Get("linkedinClientSecret") == "" || await settings.Get("linkedinPersonalCallback") != callback) throw new DeskError("The app owner must register and enable the LinkedIn callback for this website first.", 503);
        var state = new PersonalOAuthState(Convert.ToHexString(RandomNumberGenerator.GetBytes(32)), callback, DateTime.UtcNow.AddMinutes(10));
        Write("State", state, state.ExpiresAt);
        return "https://www.linkedin.com/oauth/v2/authorization?response_type=code&client_id=" + Uri.EscapeDataString(id) + "&redirect_uri=" + Uri.EscapeDataString(callback) + "&scope=openid%20profile%20email&state=" + state.Nonce;
    }
    public async Task<IResult> FinishLinkedIn(SettingsService settings, IHttpClientFactory factory)
    {
        var state = Read<PersonalOAuthState>("State");
        Clear("State");
        if (state == null || state.ExpiresAt <= DateTime.UtcNow || state.Callback != Callback || state.Nonce != Context.Request.Query["state"].ToString()) throw new DeskError("LinkedIn sign-in expired or the browser state is missing. Start again in Settings.");
        if (Context.Request.Query.ContainsKey("error")) return Results.Redirect("/?personalLinkedin=cancelled#settings");
        var code = Context.Request.Query["code"].ToString();
        if (string.IsNullOrWhiteSpace(code) || code.Length > 5000) throw new DeskError("LinkedIn did not return a valid authorization code.");
        using var client = factory.CreateClient(); client.Timeout = TimeSpan.FromSeconds(30);
        using var response = await client.PostAsync("https://www.linkedin.com/oauth/v2/accessToken", new FormUrlEncodedContent(new Dictionary<string, string> { ["grant_type"] = "authorization_code", ["code"] = code, ["client_id"] = await settings.Get("linkedinClientId"), ["client_secret"] = await settings.Get("linkedinClientSecret"), ["redirect_uri"] = state.Callback }));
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
        Write("LinkedIn", new PersonalLinkedIn(sub, name, email, bearer, expires), expires);
        return Results.Redirect("/?personalLinkedin=connected#settings");
    }
}
