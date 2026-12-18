using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Options;

namespace NetSuiteDashboard.NetSuite;

/// <summary>
/// Executes SuiteQL through SuiteTalk REST: POST /services/rest/query/v1/suiteql?limit=&amp;offset=
/// Handles auth, paging, the account concurrency limit (429), transient errors and token expiry.
/// </summary>
public sealed class SuiteQlClient(
    IHttpClientFactory httpFactory,
    NetSuiteTokenProvider tokens,
    IOptionsMonitor<NetSuiteOptions> options,
    ILogger<SuiteQlClient> log)
{
    /// <summary>Largest page the endpoint accepts.</summary>
    public const int MaxPageSize = 1000;

    private SemaphoreSlim? _throttle;
    private int _throttleSize;
    private readonly object _throttleLock = new();

    public async Task<SuiteQlPage> QueryPageAsync(string sql, int limit, int offset, CancellationToken ct = default)
    {
        limit = Math.Clamp(limit, 1, MaxPageSize);
        var o = options.CurrentValue;
        var url = $"{o.SuiteQlUrl}?limit={limit}&offset={offset}";
        var payload = JsonSerializer.Serialize(new { q = sql });

        var throttle = GetThrottle(o.MaxConcurrentRequests);
        await throttle.WaitAsync(ct);
        try
        {
            var sw = Stopwatch.StartNew();
            for (var attempt = 0; ; attempt++)
            {
                var token = await tokens.GetAccessTokenAsync(forceRefresh: false, ct);
                using var req = new HttpRequestMessage(HttpMethod.Post, url)
                {
                    Content = new StringContent(payload, Encoding.UTF8, "application/json"),
                };
                req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
                req.Headers.Add("Prefer", "transient"); // required by the SuiteQL endpoint

                HttpResponseMessage response;
                try
                {
                    response = await httpFactory.CreateClient(NetSuiteTokenProvider.HttpClientName).SendAsync(req, ct);
                }
                catch (HttpRequestException ex) when (attempt < o.MaxRetries)
                {
                    // dropped connection / DNS blip: back off and try again
                    log.LogWarning(ex, "SuiteQL network error, retry {Attempt}", attempt + 1);
                    await Task.Delay(TimeSpan.FromMilliseconds(Math.Pow(2, attempt) * 750), ct);
                    continue;
                }
                using var resp = response;
                var body = await resp.Content.ReadAsStringAsync(ct);

                if (resp.IsSuccessStatusCode)
                {
                    var page = Parse(body, offset);
                    log.LogDebug("SuiteQL {Rows} rows (offset {Offset}) in {Ms} ms", page.Rows.Count, offset, sw.ElapsedMilliseconds);
                    return page;
                }

                if (resp.StatusCode == HttpStatusCode.Unauthorized && attempt == 0)
                {
                    tokens.Invalidate(); // token revoked or expired early: get a new one and retry once
                    continue;
                }

                var retryable = resp.StatusCode is HttpStatusCode.TooManyRequests or HttpStatusCode.ServiceUnavailable
                    or HttpStatusCode.BadGateway or HttpStatusCode.GatewayTimeout;
                if (retryable && attempt < o.MaxRetries)
                {
                    var delay = resp.Headers.RetryAfter?.Delta
                                ?? TimeSpan.FromMilliseconds(Math.Pow(2, attempt) * 750 + Random.Shared.Next(0, 400));
                    log.LogWarning("SuiteQL {Status}, retry {Attempt} in {Delay}", (int)resp.StatusCode, attempt + 1, delay);
                    await Task.Delay(delay, ct);
                    continue;
                }

                var (code, detail) = ReadError(body);
                log.LogError("SuiteQL failed {Status} {Code}: {Detail}\n{Sql}", (int)resp.StatusCode, code, detail, sql);
                throw new NetSuiteException($"NetSuite returned {(int)resp.StatusCode}: {detail}", resp.StatusCode, code, sql);
            }
        }
        finally
        {
            throttle.Release();
        }
    }

    /// <summary>Streams every row, 1,000 at a time, up to <paramref name="maxRows"/>.</summary>
    public async IAsyncEnumerable<SuiteQlRow> StreamAsync(string sql, int maxRows, [EnumeratorCancellation] CancellationToken ct = default)
    {
        var offset = 0;
        var returned = 0;
        while (returned < maxRows)
        {
            var page = await QueryPageAsync(sql, MaxPageSize, offset, ct);
            foreach (var row in page.Rows)
            {
                if (returned++ >= maxRows) yield break;
                yield return row;
            }
            if (!page.HasMore || page.Rows.Count == 0) yield break;
            offset += MaxPageSize; // keep offsets a multiple of the page size
            if (offset >= 100_000)
            {
                log.LogWarning("SuiteQL REST cannot page beyond 100,000 rows; narrow the query (e.g. by date) to read more.");
                yield break;
            }
        }
    }

    public async Task<IReadOnlyList<SuiteQlRow>> QueryAllAsync(string sql, int? maxRows = null, CancellationToken ct = default)
    {
        var list = new List<SuiteQlRow>();
        await foreach (var row in StreamAsync(sql, maxRows ?? options.CurrentValue.MaxExportRows, ct))
            list.Add(row);
        return list;
    }

    private SemaphoreSlim GetThrottle(int size)
    {
        size = Math.Max(1, size);
        lock (_throttleLock)
        {
            if (_throttle is null || _throttleSize != size)
            {
                _throttle = new SemaphoreSlim(size, size);
                _throttleSize = size;
            }
            return _throttle;
        }
    }

    private static SuiteQlPage Parse(string body, int offset)
    {
        using var doc = JsonDocument.Parse(body);
        var root = doc.RootElement;
        var rows = new List<SuiteQlRow>();
        if (root.TryGetProperty("items", out var items))
        {
            foreach (var item in items.EnumerateArray())
            {
                var dict = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
                foreach (var prop in item.EnumerateObject())
                {
                    if (prop.NameEquals("links")) continue;
                    dict[prop.Name] = prop.Value.ValueKind switch
                    {
                        JsonValueKind.Null or JsonValueKind.Undefined => null,
                        JsonValueKind.String => prop.Value.GetString(),
                        _ => prop.Value.GetRawText(),
                    };
                }
                rows.Add(new SuiteQlRow(dict));
            }
        }
        var total = root.TryGetProperty("totalResults", out var t) && t.TryGetInt32(out var ti) ? ti : rows.Count;
        var hasMore = root.TryGetProperty("hasMore", out var h) && h.ValueKind == JsonValueKind.True;
        return new SuiteQlPage(rows, total, hasMore, offset);
    }

    private static (string? Code, string Detail) ReadError(string body)
    {
        try
        {
            using var doc = JsonDocument.Parse(body);
            if (doc.RootElement.TryGetProperty("o:errorDetails", out var details) && details.GetArrayLength() > 0)
            {
                var first = details[0];
                var code = first.TryGetProperty("o:errorCode", out var c) ? c.GetString() : null;
                var detail = first.TryGetProperty("detail", out var d) ? d.GetString() : null;
                return (code, detail ?? body);
            }
            if (doc.RootElement.TryGetProperty("title", out var title))
                return (null, title.GetString() ?? body);
        }
        catch (JsonException)
        {
            // fall through: not JSON
        }
        return (null, body.Length > 500 ? body[..500] : body);
    }
}
