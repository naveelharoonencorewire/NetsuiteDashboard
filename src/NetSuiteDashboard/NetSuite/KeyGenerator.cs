using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace NetSuiteDashboard.NetSuite;

/// <summary>
/// Creates the key pair for NetSuite's OAuth 2.0 M2M setup without needing OpenSSL:
///   dotnet run -- --generate-key C:\NetSuiteKeys
/// Writes netsuite-private.pem (keep on this machine) and netsuite-public.pem (upload to NetSuite).
/// </summary>
public static class KeyGenerator
{
    public static int Run(string[] args)
    {
        var i = Array.IndexOf(args, "--generate-key");
        var folder = i >= 0 && i + 1 < args.Length && !args[i + 1].StartsWith("--", StringComparison.Ordinal)
            ? args[i + 1]
            : Path.Combine(Environment.CurrentDirectory, "keys");

        Directory.CreateDirectory(folder);
        var privatePath = Path.Combine(folder, "netsuite-private.pem");
        var publicPath = Path.Combine(folder, "netsuite-public.pem");

        if (File.Exists(privatePath) && !args.Contains("--force"))
        {
            Console.WriteLine($"{privatePath} already exists. Add --force to replace it (the old certificate in NetSuite will stop working).");
            return 1;
        }

        using var rsa = RSA.Create(3072);
        var request = new CertificateRequest("CN=netsuite-dashboard", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pss);
        // NetSuite accepts certificates valid for at most two years.
        using var cert = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddMinutes(-5), DateTimeOffset.UtcNow.AddDays(730));

        File.WriteAllText(privatePath, rsa.ExportPkcs8PrivateKeyPem());
        File.WriteAllText(publicPath, cert.ExportCertificatePem());

        Console.WriteLine("Key pair created:");
        Console.WriteLine($"  Private key (keep here, never share): {privatePath}");
        Console.WriteLine($"  Certificate (upload to NetSuite):     {publicPath}");
        Console.WriteLine($"  Certificate expires:                  {cert.NotAfter:yyyy-MM-dd}");
        Console.WriteLine();
        Console.WriteLine($"Set NetSuite:PrivateKeyPath to {privatePath}");
        return 0;
    }
}
