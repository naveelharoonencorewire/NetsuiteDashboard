using System.Globalization;

namespace NetSuiteDashboard.Components.Shared;

public static class Fmt
{
    private static readonly CultureInfo Culture = CultureInfo.GetCultureInfo("en-US");

    /// <summary>Compact amount: 1.2M, 845.3K, 920.</summary>
    public static string Compact(decimal v)
    {
        var a = Math.Abs(v);
        return a switch
        {
            >= 1_000_000_000m => (v / 1_000_000_000m).ToString("0.##", Culture) + "B",
            >= 1_000_000m => (v / 1_000_000m).ToString("0.##", Culture) + "M",
            >= 10_000m => (v / 1_000m).ToString("0.#", Culture) + "K",
            _ => v.ToString("#,0", Culture),
        };
    }

    public static string Money(decimal v) => v.ToString("#,0.00", Culture);

    public static string Number(decimal v) => v.ToString("#,0.##", Culture);

    public static string Number(long v) => v.ToString("#,0", Culture);

    public static string Percent(decimal part, decimal whole) =>
        whole == 0 ? "" : (part / whole).ToString("P0", Culture).Replace(" %", "%");

    public static string Date(DateOnly? d) => d?.ToString("MMM d, yyyy", Culture) ?? "";

    /// <summary>"2026-03" → "Mar 26".</summary>
    public static string Month(string period) =>
        DateOnly.TryParseExact(period + "-01", "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d)
            ? d.ToString("MMM yy", Culture) : period;
}
