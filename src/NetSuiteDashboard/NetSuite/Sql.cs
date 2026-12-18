using System.Globalization;
using System.Text.RegularExpressions;

namespace NetSuiteDashboard.NetSuite;

/// <summary>
/// SuiteQL over REST has no bind parameters, so every user-supplied value goes through these helpers.
/// Only dates, integers, whitelisted codes and escaped string literals ever reach a query.
/// </summary>
public static partial class Sql
{
    public static string Date(DateOnly d) =>
        $"TO_DATE('{d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}', 'YYYY-MM-DD')";

    public static string Int(long value) => value.ToString(CultureInfo.InvariantCulture);

    /// <summary>A quoted string literal with single quotes doubled.</summary>
    public static string Str(string value) => "'" + value.Replace("'", "''") + "'";

    /// <summary>Pattern for case-insensitive LIKE: wildcards in the input are treated literally.</summary>
    public static string LikeContains(string value)
    {
        var cleaned = value.Trim().ToUpperInvariant()
            .Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_");
        return Str("%" + cleaned + "%") + " ESCAPE '\\'";
    }

    /// <summary>Status codes are one or two letters (A, B, …) — anything else is rejected.</summary>
    public static string? StatusCode(string? code) =>
        code is not null && StatusRegex().IsMatch(code) ? Str(code) : null;

    [GeneratedRegex("^[A-Za-z]{1,2}$")]
    private static partial Regex StatusRegex();
}
