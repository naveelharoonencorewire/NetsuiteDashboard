using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;

namespace NetSuiteDashboard.NetSuite;

/// <summary>
/// In-memory cache in front of <see cref="SuiteQlClient"/>. Identical queries issued by several
/// users or components at once share one NetSuite call. "Refresh" bumps a generation number
/// so every cached result is bypassed at once.
/// </summary>
public sealed class CachedQueryService(SuiteQlClient client, IMemoryCache cache, IOptionsMonitor<NetSuiteOptions> options, TimeProvider time)
{
    private readonly ConcurrentDictionary<string, Lazy<Task<object>>> _inFlight = new();
    private long _generation;

    public DateTimeOffset LastClearedAt { get; private set; } = time.GetUtcNow();

    public void ClearAll()
    {
        Interlocked.Increment(ref _generation);
        LastClearedAt = time.GetUtcNow();
    }

    public Task<IReadOnlyList<SuiteQlRow>> AllAsync(string sql, int? maxRows = null, CancellationToken ct = default) =>
        GetAsync($"all:{maxRows}:{sql}", () => client.QueryAllAsync(sql, maxRows, CancellationToken.None), ct);

    public Task<SuiteQlPage> PageAsync(string sql, int limit, int offset, CancellationToken ct = default) =>
        GetAsync($"page:{limit}:{offset}:{sql}", () => client.QueryPageAsync(sql, limit, offset, CancellationToken.None), ct);

    // The shared NetSuite call is not tied to any one caller's cancellation token, so a user
    // navigating away does not fail the same query for everyone else waiting on it.
    private async Task<T> GetAsync<T>(string rawKey, Func<Task<T>> factory, CancellationToken ct) where T : class
    {
        var key = $"sq:{Interlocked.Read(ref _generation)}:{Hash(rawKey)}";
        if (cache.TryGetValue(key, out T? hit) && hit is not null) return hit;

        var lazy = _inFlight.GetOrAdd(key, _ => new Lazy<Task<object>>(async () => await factory()));
        try
        {
            var result = (T)await lazy.Value.WaitAsync(ct);
            cache.Set(key, result, TimeSpan.FromMinutes(Math.Max(1, options.CurrentValue.CacheMinutes)));
            return result;
        }
        finally
        {
            _inFlight.TryRemove(key, out _);
        }
    }

    private static string Hash(string s) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(s)));
}
