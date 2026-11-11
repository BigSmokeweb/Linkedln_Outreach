using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Data.Sqlite;
using System.Collections.Concurrent;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace LeadDesk;

public interface ISettingsReader { Task<string> Get(string key); }
public record WorkspaceScope(string Key, string OwnerId, bool IsOwner, bool LocalConsole, PersonalLinkedIn? Identity);

// A verified LinkedIn subject selects a separate database. Client IDs, query strings,
// lead owner fields and browser-supplied workspace IDs never select a workspace.
public sealed class WorkspaceHost(IConfiguration config)
{
    readonly ConcurrentDictionary<string, SemaphoreSlim> locks = new();
    readonly ConcurrentDictionary<string, string> initialized = new();
    public string OwnerId { get; private set; } = "";
    public string DataDirectory => Path.GetFullPath(config["DataDirectory"] ?? ".data");
    public string OwnerKey => Hash("owner:" + OwnerId);
    public bool DesktopMode => DesktopHosting.Enabled(config);
    public static string Hash(string value) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value))).ToLowerInvariant();
    public void ConfigureRoot(DbContextOptionsBuilder options)
    {
#if PORTABLE_SQLITE
        if (config["Database:Provider"]?.Equals("MySql", StringComparison.OrdinalIgnoreCase) == true) throw new InvalidOperationException("The portable edition uses SQLite. Use the server edition for MySQL.");
        options.UseSqlite(config["Database:ConnectionString"]!);
#else
        if (config["Database:Provider"]?.Equals("MySql", StringComparison.OrdinalIgnoreCase) == true) options.UseMySQL(config["Database:ConnectionString"]!);
        else options.UseSqlite(config["Database:ConnectionString"]!);
#endif
    }
    public DeskDb Root()
    {
        var options = new DbContextOptionsBuilder<DeskDb>(); ConfigureRoot(options);
        return new(options.Options) { WorkspaceKey = OwnerId == "" ? "" : OwnerKey, IsOwnerWorkspace = true };
    }
    public async Task Initialize()
    {
        await using var root = Root(); await Seed.Initialize(root); OwnerId = await Seed.WorkspaceOwner(root);
    }
    string DatabasePath(string key)
    {
        if (!Regex.IsMatch(key, "^[a-f0-9]{64}$")) throw new DeskError("Invalid workspace access.", 403);
        return Path.Combine(DataDirectory, "workspaces", key, "workspace.db");
    }
    public void Configure(DbContextOptionsBuilder options, WorkspaceScope scope)
    {
        if (scope.IsOwner) ConfigureRoot(options);
        else options.UseSqlite(new SqliteConnectionStringBuilder { DataSource = DatabasePath(scope.Key) }.ToString());
    }
    public DeskDb Open(WorkspaceScope scope)
    {
        var options = new DbContextOptionsBuilder<DeskDb>(); Configure(options, scope);
        return new(options.Options) { WorkspaceKey = scope.Key, IsOwnerWorkspace = scope.IsOwner };
    }
    public async Task<WorkspaceScope> ForIdentity(PersonalLinkedIn identity, string clientId)
    {
        await using var root = Root();
        var original = await root.LinkedInAccounts.FindAsync(OwnerId);
        var originalClientId = (await root.Settings.FindAsync("linkedinClientId"))?.Value ?? config["Secrets:linkedinClientId"] ?? "";
        if (original != null && original.Sub == identity.Sub && clientId == originalClientId) return new(OwnerKey, OwnerId, true, false, identity);
        var key = Hash("linkedin:" + clientId + ":" + identity.Sub);
        if (!initialized.TryGetValue(key, out var owner))
        {
            var gate = locks.GetOrAdd(key, _ => new SemaphoreSlim(1, 1)); await gate.WaitAsync();
            try
            {
                if (!initialized.TryGetValue(key, out owner))
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(DatabasePath(key))!);
                    await using var db = Open(new(key, "", false, false, identity));
                    await Seed.Initialize(db); owner = await Seed.WorkspaceOwner(db);
                    var person = await db.Staff.FindAsync(owner);
                    if (person!.Name == "Workspace") { person.Name = identity.Name; if (identity.Email != "") person.Email = identity.Email; await db.SaveChangesAsync(); }
                    initialized[key] = owner;
                }
            }
            finally { gate.Release(); }
        }
        return new(key, owner!, false, false, identity);
    }
    public async Task<WorkspaceScope> ForExtension(string key)
    {
        if (key == OwnerKey) return new(key, OwnerId, true, false, null);
        if (!File.Exists(DatabasePath(key))) throw new DeskError("Browser capture is not paired with an existing workspace.", 403);
        await using var db = Open(new(key, "", false, false, null));
        var owner = await db.Settings.FindAsync("workspaceOwnerId");
        if (owner == null || !await db.Staff.AnyAsync(s => s.Id == owner.Value && s.Active)) throw new DeskError("Workspace access is unavailable.", 403);
        return new(key, owner.Value, false, false, null);
    }
    public WorkspaceScope LocalOwner() => new(OwnerKey, OwnerId, true, true, null);
    public async Task BindFirstDesktopIdentity(PersonalLinkedIn identity)
    {
        if (!DesktopMode || identity.ClientId == "") return;
        var gate = locks.GetOrAdd("desktop-owner", _ => new SemaphoreSlim(1, 1)); await gate.WaitAsync();
        try
        {
            await using var db = Root();
            if (await db.LinkedInAccounts.FindAsync(OwnerId) != null) return;
            var clientId = await db.Settings.FindAsync("linkedinClientId");
            if (clientId != null && clientId.Value != "" && clientId.Value != identity.ClientId) return;
            if (clientId == null) { clientId = new() { Key = "linkedinClientId" }; db.Settings.Add(clientId); }
            clientId.Value = identity.ClientId;
            db.LinkedInAccounts.Add(new() { StaffId = OwnerId, Sub = identity.Sub, Name = identity.Name, Email = identity.Email, ExpiresAt = identity.ExpiresAt, ProtectedToken = "" });
            await db.SaveChangesAsync();
        }
        finally { gate.Release(); }
    }
    static string SessionKey(PersonalLinkedIn identity) => "revoked:" + Hash(identity.Sub + ":" + identity.ClientId + ":" + (identity.SessionId == "" ? identity.Token : identity.SessionId));
    public async Task<bool> IsRevoked(PersonalLinkedIn identity)
    {
        await using var db = Root(); var row = await db.Settings.FindAsync(SessionKey(identity));
        return row != null && DateTime.TryParse(row.Value, out var expires) && expires.ToUniversalTime() > DateTime.UtcNow;
    }
    public async Task Revoke(PersonalLinkedIn identity)
    {
        await using var db = Root(); var key = SessionKey(identity); var row = await db.Settings.FindAsync(key);
        if (row == null) { row = new() { Key = key }; db.Settings.Add(row); }
        row.Value = identity.ExpiresAt.ToUniversalTime().ToString("O"); await db.SaveChangesAsync();
    }
}

public sealed class RootSettings(WorkspaceHost host, IDataProtectionProvider protection, IConfiguration config) : ISettingsReader
{
    public async Task<string> Get(string key) { await using var db = host.Root(); return await new SettingsService(db, protection, config).Get(key); }
}

public sealed class WorkspaceAccess(WorkspaceHost host, PersonalConnections personal, RootSettings provider, IHttpContextAccessor accessor)
{
    public WorkspaceScope Current => accessor.HttpContext?.Items["WorkspaceScope"] as WorkspaceScope ?? throw new DeskError("Sign in with LinkedIn to open your workspace.", 401);
    public async Task<bool> Select(HttpContext context, string? extensionKey = null)
    {
        WorkspaceScope? scope = null;
        if (extensionKey != null) scope = await host.ForExtension(extensionKey);
        else
        {
            var identity = personal.LinkedIn;
            if (identity != null && identity.ExpiresAt > DateTime.UtcNow && identity.Sub != "" && !await host.IsRevoked(identity))
            {
                // The first verified desktop identity adopts the existing local workspace,
                // so adding LinkedIn after Gemini/capture does not hide those keys or leads.
                if (context.Request.Headers["X-Lead-Desk-Public-Origin"].Count == 0 &&
                    context.Connection.RemoteIpAddress is IPAddress local && IPAddress.IsLoopback(local) &&
                    (context.Request.Host.Host is "localhost" or "127.0.0.1" or "[::1]")) await host.BindFirstDesktopIdentity(identity);
                // The protected identity was verified through this exact developer app's OAuth flow.
                var clientId = identity.ClientId == "" ? await provider.Get("linkedinClientId") : identity.ClientId;
                scope = await host.ForIdentity(identity, clientId);
            }
            // Only an unproxied loopback request can use the recovery/owner console.
            // The public gateway always overwrites and sends its public-origin marker.
            if (scope == null && context.Request.Headers["X-Lead-Desk-Public-Origin"].Count == 0 &&
                context.Connection.RemoteIpAddress is IPAddress remote && IPAddress.IsLoopback(remote) &&
                (context.Request.Host.Host is "localhost" or "127.0.0.1" or "[::1]")) scope = host.LocalOwner();
        }
        if (scope == null) return false;
        context.Items["WorkspaceScope"] = scope; context.Items["WorkspaceOwnerId"] = scope.OwnerId; return true;
    }
}
