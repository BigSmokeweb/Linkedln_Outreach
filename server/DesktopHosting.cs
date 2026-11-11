using System.Diagnostics;
using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;

namespace LeadDesk;

// Enabled only in the portable distribution. The web/server edition keeps its existing defaults.
public static class DesktopHosting
{
    public static string DefaultDirectory => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "NoLegalPaisa", "LeadDesk");
    public static bool Enabled(IConfiguration config) => config.GetValue<bool>("Desktop:Enabled");
    static int Port(IConfiguration config, string key, int fallback) { var value = config.GetValue<int?>(key) ?? fallback; if (value is < 1024 or > 65535) throw new InvalidOperationException("Desktop ports must be between 1024 and 65535."); return value; }
    public static string HttpUrl(IConfiguration config) => "http://127.0.0.1:" + Port(config, "Desktop:HttpPort", 5080);
    public static string SecureUrl(IConfiguration config) => "https://localhost:" + Port(config, "Desktop:HttpsPort", 7443);
    static string CertificatePath(string directory) => Path.Combine(directory, "certificates", "localhost.pfx");
    public static bool Command(IConfiguration config, string directory)
    {
        if (!Enabled(config)) return false;
        var command = config["Desktop:Command"];
        if (string.IsNullOrEmpty(command)) return false;
        if (command == "certificate")
        {
            var file = Path.Combine(directory, "certificates", "LeadDesk-localhost.cer");
            if (!File.Exists(file)) Console.WriteLine("Start Lead Desk once before opening its local certificate.");
            else Process.Start(new ProcessStartInfo(file) { UseShellExecute = true });
            return true;
        }
        if (command == "secure") { Process.Start(new ProcessStartInfo(SecureUrl(config) + "/#settings") { UseShellExecute = true }); return true; }
        if (command == "stop")
        {
            var file = Path.Combine(directory, "desktop-process.json");
            if (!File.Exists(file)) { Console.WriteLine("No portable Lead Desk process is recorded."); return true; }
            try
            {
                var record = JsonSerializer.Deserialize<DesktopProcess>(File.ReadAllText(file))!;
                using var process = Process.GetProcessById(record.Id);
                // A stale PID must never stop an unrelated process or another installation.
                if (process.Id != Environment.ProcessId && process.StartTime.ToUniversalTime().Ticks == record.StartTicks &&
                    string.Equals(process.MainModule?.FileName, record.Executable, StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(Environment.ProcessPath, record.Executable, StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(AppContext.BaseDirectory, record.BaseDirectory, StringComparison.OrdinalIgnoreCase))
                { process.Kill(); process.WaitForExit(10000); Console.WriteLine("Lead Desk stopped. Your saved data remains in " + directory); }
                else Console.WriteLine("The recorded process has changed. Nothing was stopped.");
            }
            catch (ArgumentException) { Console.WriteLine("Lead Desk is already stopped."); }
            return true;
        }
        throw new InvalidOperationException("Unknown desktop command.");
    }
    public static void Configure(WebApplicationBuilder builder, string directory)
    {
        if (!Enabled(builder.Configuration)) return;
        var certPath = CertificatePath(directory);
        Directory.CreateDirectory(Path.GetDirectoryName(certPath)!);
        if (!File.Exists(certPath))
        {
            using var rsa = RSA.Create(2048);
            var request = new CertificateRequest("CN=Lead Desk Localhost", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
            var names = new SubjectAlternativeNameBuilder(); names.AddDnsName("localhost"); names.AddIpAddress(IPAddress.Loopback); names.AddIpAddress(IPAddress.IPv6Loopback);
            request.CertificateExtensions.Add(names.Build());
            request.CertificateExtensions.Add(new X509BasicConstraintsExtension(false, false, 0, true));
            request.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature | X509KeyUsageFlags.KeyEncipherment, true));
            request.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension(new OidCollection { new("1.3.6.1.5.5.7.3.1") }, true));
            using var cert = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddMinutes(-5), DateTimeOffset.UtcNow.AddYears(1));
            File.WriteAllBytes(certPath, cert.Export(X509ContentType.Pfx));
            File.WriteAllBytes(Path.Combine(directory, "certificates", "LeadDesk-localhost.cer"), cert.Export(X509ContentType.Cert));
        }
        // Windows Schannel needs a user-key container; it cannot serve this certificate
        // with EphemeralKeySet. Loading does not install or trust the certificate.
        var certificate = X509CertificateLoader.LoadPkcs12FromFile(certPath, null, X509KeyStorageFlags.UserKeySet);
        builder.WebHost.UseUrls(HttpUrl(builder.Configuration), SecureUrl(builder.Configuration));
        builder.WebHost.ConfigureKestrel(options => options.ConfigureHttpsDefaults(https => https.ServerCertificate = certificate));
    }
    public static void Started(WebApplication app, string directory)
    {
        if (!Enabled(app.Configuration)) return;
        app.Lifetime.ApplicationStarted.Register(() =>
        {
            using var process = Process.GetCurrentProcess();
            File.WriteAllText(Path.Combine(directory, "desktop-process.json"), JsonSerializer.Serialize(new DesktopProcess(process.Id, process.StartTime.ToUniversalTime().Ticks, Environment.ProcessPath!, AppContext.BaseDirectory)));
            Console.WriteLine("Portable Lead Desk is ready: " + HttpUrl(app.Configuration));
            Console.WriteLine("Private data: " + directory);
            if (!app.Configuration.GetValue<bool>("Desktop:NoBrowser"))
                try { Process.Start(new ProcessStartInfo(HttpUrl(app.Configuration)) { UseShellExecute = true }); } catch { Console.WriteLine("Open the address above in your browser."); }
        });
    }
    sealed record DesktopProcess(int Id, long StartTicks, string Executable, string BaseDirectory);
}
