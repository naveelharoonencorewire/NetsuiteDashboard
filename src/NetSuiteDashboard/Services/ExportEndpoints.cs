using System.Globalization;
using System.Text;
using NetSuiteDashboard.Modules;
using NetSuiteDashboard.NetSuite;
using Microsoft.Extensions.Options;

namespace NetSuiteDashboard.Services;

public static class ExportEndpoints
{
    /// <summary>
    /// GET /export/{module}.csv?from=2026-01-01&amp;to=2026-12-31&amp;subsidiary=1&amp;status=B&amp;search=acme
    /// Streams every matching row (up to NetSuite:MaxExportRows) straight from NetSuite, 1,000 rows per call.
    /// </summary>
    public static IEndpointRouteBuilder MapExportEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/export/{module}.csv", async (string module, DateOnly? from, DateOnly? to, int? subsidiary, string? status, string? search,
            ModuleCatalog catalog, SuiteQlClient client, IOptionsMonitor<NetSuiteOptions> options, HttpContext http, CancellationToken ct) =>
        {
            var m = catalog.Find(module);
            if (m is null) return Results.NotFound();

            var defaults = DashboardFilter.YearToDate();
            var filter = new DashboardFilter
            {
                From = from ?? defaults.From, To = to ?? defaults.To, SubsidiaryId = subsidiary, Status = status, Search = search,
            };

            // Fetch the first row before writing anything, so configuration or query errors
            // come back as a proper error response instead of a truncated CSV.
            var rows = client.StreamAsync(QueryFactory.Export(m, filter), options.CurrentValue.MaxExportRows, ct).GetAsyncEnumerator(ct);
            bool hasRow;
            try
            {
                hasRow = await rows.MoveNextAsync();
            }
            catch (NetSuiteException ex)
            {
                await rows.DisposeAsync();
                return Results.Problem(ex.Message, statusCode: StatusCodes.Status502BadGateway, title: "NetSuite export failed");
            }

            http.Response.ContentType = "text/csv; charset=utf-8";
            http.Response.Headers.ContentDisposition = $"attachment; filename=\"{m.Key}_{filter.From:yyyyMMdd}_{filter.To:yyyyMMdd}.csv\"";

            await using (rows)
            await using (var writer = new StreamWriter(http.Response.Body, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true)))
            {
                await writer.WriteLineAsync("Internal ID,Number,Date,Status,Name,Subsidiary,Currency,Amount,Open Amount,Due Date,Other Ref,Memo");
                while (hasRow)
                {
                    var r = DashboardService.MapRow(rows.Current);
                    await writer.WriteLineAsync(string.Join(',',
                        r.Id.ToString(CultureInfo.InvariantCulture), Csv(r.Number), r.Date?.ToString("yyyy-MM-dd") ?? "", Csv(r.Status),
                        Csv(r.Counterparty), Csv(r.Subsidiary), Csv(r.Currency), r.Amount.ToString(CultureInfo.InvariantCulture),
                        r.OpenAmount.ToString(CultureInfo.InvariantCulture), r.DueDate?.ToString("yyyy-MM-dd") ?? "", Csv(r.OtherRef), Csv(r.Memo)));
                    hasRow = await rows.MoveNextAsync();
                }
            }
            return Results.Empty;
        });
        return app;
    }

    private static string Csv(string value)
    {
        if (string.IsNullOrEmpty(value)) return "";
        // Guard against spreadsheet formula injection.
        if (value[0] is '=' or '+' or '-' or '@') value = "'" + value;
        return value.IndexOfAny([',', '"', '\n', '\r']) >= 0 ? "\"" + value.Replace("\"", "\"\"") + "\"" : value;
    }
}
