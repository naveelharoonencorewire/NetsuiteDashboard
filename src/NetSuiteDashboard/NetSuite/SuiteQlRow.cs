using System.Globalization;

namespace NetSuiteDashboard.NetSuite;

/// <summary>
/// One row of a SuiteQL result. The REST endpoint lower-cases column names and returns
/// most values as strings, so typed getters parse with the invariant culture.
/// Select dates with TO_CHAR(col, 'YYYY-MM-DD') so they parse regardless of the role's date format.
/// </summary>
public sealed class SuiteQlRow(Dictionary<string, string?> values)
{
    public IReadOnlyDictionary<string, string?> Values => values;

    public string? this[string column] => values.TryGetValue(column, out var v) ? v : null;

    public string Str(string column, string fallback = "") => this[column] ?? fallback;

    public decimal Dec(string column) =>
        decimal.TryParse(this[column], NumberStyles.Float, CultureInfo.InvariantCulture, out var d) ? d : 0m;

    public decimal? DecOrNull(string column) =>
        decimal.TryParse(this[column], NumberStyles.Float, CultureInfo.InvariantCulture, out var d) ? d : null;

    public long Long(string column) =>
        long.TryParse(this[column], NumberStyles.Integer, CultureInfo.InvariantCulture, out var l) ? l
        : (long)Dec(column);

    public int Int(string column) => (int)Long(column);

    public DateOnly? Date(string column) =>
        DateOnly.TryParseExact(this[column], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : null;

    public bool Bool(string column) => this[column] is "T" or "true" or "True";
}

public sealed record SuiteQlPage(IReadOnlyList<SuiteQlRow> Rows, int TotalResults, bool HasMore, int Offset);
