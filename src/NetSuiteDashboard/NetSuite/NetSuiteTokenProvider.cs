using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Options;

namespace NetSuiteDashboard.NetSuite;

/// <summary>
/// OAuth 2.0 client-credentials (machine-to-machine) flow for NetSuite.
/// Builds a JWT client assertion signed with the private key that matches the certificate
/// uploaded to NetSuite, exchanges it for an access token (valid 60 min) and caches it.
/// </summary>
public sealed class NetSuiteTokenProvider(
    IHttpClientFactory httpFactory,
    IOptionsMonitor<NetSuiteOptions> options,
    TimeProvider time,
    ILogger<NetSuiteTokenProvider> log)
{
    public const string HttpClientName = "netsuite";

    private readonly SemaphoreSlim _gate = new(1, 1);
    private string? _accessToken;
    private DateTimeOffset _expiresAt;

    public DateTimeOffset? ExpiresAt => _accessToken is null ? null : _expiresAt;

    public async Task<string> GetAccessTokenAsync(bool forceRefresh = false, CancellationToken ct = default)
    {
        if (!forceRefresh && _accessToken is not null && time.GetUtcNow() < _expiresAt.AddMinutes(-5))
            return _accessToken;

        await _gate.WaitAsync(ct);
        try
        {
            if (!forceRefresh && _accessToken is not null && time.GetUtcNow() < _expiresAt.AddMinutes(-5))
                return _accessToken;

            var o = options.CurrentValue;
            var problems = o.Validate().ToList();
            if (problems.Count > 0)
                throw new NetSuiteException("NetSuite is not configured: " + string.Join(" ", problems));

            var assertion = BuildClientAssertion(o, time.GetUtcNow());
            using var form = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["grant_type"] = "client_credentials",
                ["client_assertion_type"] = "urn:ietf:params:oauth:client-assertion-type:jwt-bearer",
                ["client_assertion"] = assertion,
            });

            var http = httpFactory.CreateClient(HttpClientName);
            using var resp = await http.PostAsync(o.TokenUrl, form, ct);
            var body = await resp.Content.ReadAsStringAsync(ct);
            if (!resp.IsSuccessStatusCode)
            {
                log.LogError("NetSuite token request failed {Status}: {Body}", (int)resp.StatusCode, body);
                throw new NetSuiteException(
                    $"Token request failed ({(int)resp.StatusCode}). Check AccountId, ClientId, CertificateId, the role mapping " +
                    $"in the M2M setup and that the integration has 'Client Credentials' enabled. Response: {Truncate(body, 400)}",
                    resp.StatusCode);
            }

            using var doc = JsonDocument.Parse(body);
            var root = doc.RootElement;
            _accessToken = root.GetProperty("access_token").GetString()
                           ?? throw new NetSuiteException("Token response had no access_token.");
            // NetSuite returns expires_in as a string ("3600").
            var expiresIn = 3600;
            if (root.TryGetProperty("expires_in", out var exp))
            {
                if (exp.ValueKind == JsonValueKind.Number) expiresIn = exp.GetInt32();
                else if (exp.ValueKind == JsonValueKind.String && int.TryParse(exp.GetString(), out var s)) expiresIn = s;
            }
            _expiresAt = time.GetUtcNow().AddSeconds(expiresIn);
            log.LogInformation("Obtained NetSuite access token, valid until {ExpiresAt:u}", _expiresAt);
            return _accessToken;
        }
        finally
        {
            _gate.Release();
        }
    }

    public void Invalidate() => _accessToken = null;

    internal static string BuildClientAssertion(NetSuiteOptions o, DateTimeOffset now)
    {
        var alg = o.SigningAlgorithm.Trim().ToUpperInvariant();
        var header = new Dictionary<string, object>
        {
            ["alg"] = alg,
            ["typ"] = "JWT",
            ["kid"] = o.CertificateId,
        };
        var iat = now.ToUnixTimeSeconds();
        var payload = new Dictionary<string, object>
        {
            ["iss"] = o.ClientId,
            ["scope"] = o.EffectiveScopes,
            ["aud"] = o.TokenUrl,
            ["iat"] = iat,
            ["exp"] = iat + 3600, // NetSuite rejects assertions valid for more than 60 minutes
        };

        var signingInput = $"{B64Url(JsonSerializer.SerializeToUtf8Bytes(header))}.{B64Url(JsonSerializer.SerializeToUtf8Bytes(payload))}";
        var data = Encoding.ASCII.GetBytes(signingInput);
        var pem = !string.IsNullOrWhiteSpace(o.PrivateKeyPem) ? o.PrivateKeyPem! : File.ReadAllText(o.PrivateKeyPath!);

        byte[] signature;
        var hash = alg[2..] switch
        {
            "256" => HashAlgorithmName.SHA256,
            "384" => HashAlgorithmName.SHA384,
            "512" => HashAlgorithmName.SHA512,
            _ => throw new NetSuiteException($"Unsupported signing algorithm '{alg}'."),
        };

        if (alg.StartsWith("PS", StringComparison.Ordinal))
        {
            using var rsa = RSA.Create();
            rsa.ImportFromPem(pem);
            signature = rsa.SignData(data, hash, RSASignaturePadding.Pss);
        }
        else if (alg.StartsWith("ES", StringComparison.Ordinal))
        {
            using var ec = ECDsa.Create();
            ec.ImportFromPem(pem);
            // .NET defaults to IEEE P1363 (r||s), which is the format JWS requires.
            signature = ec.SignData(data, hash);
        }
        else
        {
            throw new NetSuiteException($"Unsupported signing algorithm '{alg}'. Use PS256/PS384/PS512 or ES256/ES384/ES512.");
        }

        return $"{signingInput}.{B64Url(signature)}";
    }

    private static string B64Url(byte[] bytes) =>
        Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private static string Truncate(string s, int n) => s.Length <= n ? s : s[..n] + "…";
}
