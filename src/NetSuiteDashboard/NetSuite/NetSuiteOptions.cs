namespace NetSuiteDashboard.NetSuite;

/// <summary>
/// Settings for the NetSuite connection. Bound from the "NetSuite" section of configuration.
/// Keep ClientId and the private key out of appsettings.json in production: use user-secrets,
/// environment variables (NetSuite__ClientId) or a vault.
/// </summary>
public sealed class NetSuiteOptions
{
    public const string Section = "NetSuite";

    /// <summary>Account ID exactly as shown in Setup > Company > Company Information, e.g. 1234567 or 1234567_SB1.</summary>
    public string AccountId { get; set; } = "";

    /// <summary>Consumer key (client ID) of the integration record with "Client Credentials (M2M) grant" enabled.</summary>
    public string ClientId { get; set; } = "";

    /// <summary>Certificate ID shown in Setup > Integration > OAuth 2.0 Client Credentials (M2M) Setup after uploading the public cert.</summary>
    public string CertificateId { get; set; } = "";

    /// <summary>Path to the PEM private key that matches the uploaded certificate.</summary>
    public string? PrivateKeyPath { get; set; }

    /// <summary>Alternative to PrivateKeyPath: the PEM text itself (useful with Key Vault / env vars).</summary>
    public string? PrivateKeyPem { get; set; }

    /// <summary>JWT signing algorithm. NetSuite accepts PS256/PS384/PS512 (RSA-PSS) and ES256/ES384/ES512. RS256 is no longer accepted.</summary>
    public string SigningAlgorithm { get; set; } = "PS256";

    /// <summary>OAuth scopes. Left empty here because configuration binding appends to array defaults; see EffectiveScopes.</summary>
    public string[] Scopes { get; set; } = [];

    public string[] EffectiveScopes =>
        Scopes.Where(s => !string.IsNullOrWhiteSpace(s)).Distinct(StringComparer.OrdinalIgnoreCase).DefaultIfEmpty("rest_webservices").ToArray();

    /// <summary>How long query results are cached in memory.</summary>
    public int CacheMinutes { get; set; } = 10;

    /// <summary>Upper bound on parallel calls. Keep below your account's concurrency limit (integration + user share it).</summary>
    public int MaxConcurrentRequests { get; set; } = 4;

    public int MaxRetries { get; set; } = 4;

    public int RequestTimeoutSeconds { get; set; } = 120;

    /// <summary>Hard cap for CSV export and "fetch all" calls. SuiteQL over REST cannot page past 100,000 rows.</summary>
    public int MaxExportRows { get; set; } = 100_000;

    /// <summary>Shows the ad-hoc SuiteQL page. SuiteQL is read-only, but it can read anything the integration role can see.</summary>
    public bool EnableQueryExplorer { get; set; }

    /// <summary>Optional override, e.g. for a proxy. Defaults to https://{account}.suitetalk.api.netsuite.com</summary>
    public string? BaseUrl { get; set; }

    public string AccountHost => AccountId.Trim().ToLowerInvariant().Replace('_', '-');

    public string ResolvedBaseUrl => string.IsNullOrWhiteSpace(BaseUrl)
        ? $"https://{AccountHost}.suitetalk.api.netsuite.com"
        : BaseUrl.TrimEnd('/');

    public string TokenUrl => $"{ResolvedBaseUrl}/services/rest/auth/oauth2/v1/token";

    public string SuiteQlUrl => $"{ResolvedBaseUrl}/services/rest/query/v1/suiteql";

    /// <summary>Link to a record in the NetSuite UI.</summary>
    public string UiBaseUrl => $"https://{AccountHost}.app.netsuite.com";

    public IEnumerable<string> Validate()
    {
        if (string.IsNullOrWhiteSpace(AccountId)) yield return "NetSuite:AccountId is missing.";
        if (string.IsNullOrWhiteSpace(ClientId)) yield return "NetSuite:ClientId is missing.";
        if (string.IsNullOrWhiteSpace(CertificateId)) yield return "NetSuite:CertificateId is missing.";
        if (string.IsNullOrWhiteSpace(PrivateKeyPem) && string.IsNullOrWhiteSpace(PrivateKeyPath))
            yield return "NetSuite:PrivateKeyPath (or PrivateKeyPem) is missing.";
        else if (string.IsNullOrWhiteSpace(PrivateKeyPem) && !File.Exists(PrivateKeyPath))
            yield return $"Private key file not found: {PrivateKeyPath}";
    }
}
