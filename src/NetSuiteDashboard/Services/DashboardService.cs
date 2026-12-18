using NetSuiteDashboard.Modules;
using NetSuiteDashboard.NetSuite;

namespace NetSuiteDashboard.Services;

/// <summary>Runs the queries from <see cref="QueryFactory"/> through the cache and maps rows to models.</summary>
public sealed class DashboardService(CachedQueryService q, ModuleCatalog catalog, TimeProvider time)
{
    public ModuleCatalog Catalog => catalog;

    private DateOnly Today => DateOnly.FromDateTime(time.GetLocalNow().Date);

    // ---------------------------------------------------------------- overview

    public async Task<IReadOnlyDictionary<string, ModuleSummary>> GetOverviewAsync(DashboardFilter f, CancellationToken ct = default)
    {
        var rows = await q.AllAsync(QueryFactory.OverviewSummary(catalog.All, f), ct: ct);
        var map = rows.Where(r => r["module_key"] is not null)
                      .ToDictionary(r => r.Str("module_key"), r => new ModuleSummary(r.Str("module_key"), r.Long("cnt"), r.Dec("amt"), r.Dec("open_amt")));
        foreach (var m in catalog.All)
            map.TryAdd(m.Key, new ModuleSummary(m.Key, 0, 0, 0));
        return map;
    }

    public async Task<IReadOnlyList<SeriesPoint>> GetOverviewTrendAsync(IEnumerable<string> moduleKeys, DashboardFilter f, CancellationToken ct = default)
    {
        var modules = moduleKeys.Select(catalog.Find).OfType<ModuleDefinition>().ToList();
        if (modules.Count == 0) return [];
        var rows = await q.AllAsync(QueryFactory.OverviewTrend(modules, f), ct: ct);
        return rows.Select(r => new SeriesPoint(r.Str("module_key"), r.Str("period"), r.Long("cnt"), r.Dec("amt"))).ToList();
    }

    // ---------------------------------------------------------------- module

    public async Task<ModuleSummary> GetSummaryAsync(ModuleDefinition m, DashboardFilter f, CancellationToken ct = default)
    {
        var rows = await q.AllAsync(QueryFactory.Summary(m, f), ct: ct);
        var r = rows.FirstOrDefault();
        return r is null ? new ModuleSummary(m.Key, 0, 0, 0) : new ModuleSummary(m.Key, r.Long("cnt"), r.Dec("amt"), r.Dec("open_amt"));
    }

    public async Task<IReadOnlyList<StatusSlice>> GetStatusesAsync(ModuleDefinition m, DashboardFilter f, CancellationToken ct = default)
    {
        var rows = await q.AllAsync(QueryFactory.StatusBreakdown(m, f), ct: ct);
        return rows.Select(r => new StatusSlice(r.Str("code"), StripPrefix(r.Str("name", "(none)")), r.Long("cnt"), r.Dec("amt"))).ToList();
    }

    public async Task<IReadOnlyList<TrendPoint>> GetTrendAsync(ModuleDefinition m, DashboardFilter f, CancellationToken ct = default)
    {
        var rows = await q.AllAsync(QueryFactory.MonthlyTrend(m, f), ct: ct);
        return rows.Select(r => new TrendPoint(r.Str("period"), r.Long("cnt"), r.Dec("amt"))).ToList();
    }

    public async Task<IReadOnlyList<CounterpartyTotal>> GetTopCounterpartiesAsync(ModuleDefinition m, DashboardFilter f, int top = 10, CancellationToken ct = default)
    {
        if (m.Counterparty == CounterpartyKind.None) return [];
        var page = await q.PageAsync(QueryFactory.TopCounterparties(m, f), top, 0, ct);
        return page.Rows.Select(r => new CounterpartyTotal(r.Long("id"), r.Str("name"), r.Long("cnt"), r.Dec("amt"), r.Dec("open_amt"))).ToList();
    }

    public async Task<PagedResult<TransactionRow>> GetListAsync(ModuleDefinition m, ListRequest r, CancellationToken ct = default)
    {
        var size = Math.Clamp(r.PageSize, 10, 200);
        var page = await q.PageAsync(QueryFactory.List(m, r), size, r.Page * size, ct);
        return new PagedResult<TransactionRow>(page.Rows.Select(MapRow).ToList(), page.TotalResults, r.Page, size);
    }

    internal static TransactionRow MapRow(SuiteQlRow r) => new(
        r.Long("id"), r.Str("tranid"), r.Date("trandate"), r.Str("status_code"), StripPrefix(r.Str("status_name")),
        r.Str("entity_name"), r.Str("subsidiary_name"), r.Str("currency_name"), r.Dec("amount"), r.Dec("open_amount"),
        r.Date("duedate"), r.Str("memo"), r.Str("otherrefnum"));

    // ---------------------------------------------------------------- detail

    public async Task<TransactionDetail?> GetDetailAsync(long id, CancellationToken ct = default)
    {
        var headerTask = q.AllAsync(QueryFactory.Header(id), ct: ct);
        var linesTask = q.AllAsync(QueryFactory.Lines(id), 2000, ct);
        var relatedTask = q.AllAsync(QueryFactory.Related(id), 500, ct);
        await Task.WhenAll(headerTask, linesTask, relatedTask);

        var h = headerTask.Result.FirstOrDefault();
        if (h is null) return null;

        var header = new TransactionHeader(
            h.Long("id"), h.Str("tranid"), h.Str("type"), h.Str("type_name"), StripPrefix(h.Str("status_name")),
            h.Date("trandate"), h.Date("duedate"), h.Date("shipdate"), h.Str("entity_name"), h.Str("subsidiary_name"),
            h.Str("location_name"), h.Str("department_name"), h.Str("currency_name"), h.DecOrNull("exchangerate") ?? 1m,
            h.Dec("total"), h.Dec("open_amount"), h.Str("terms_name"), h.Str("form_name"), h.Str("memo"), h.Str("otherrefnum"),
            h.Str("shipmethod_name"), h["createdfrom_id"] is null ? null : h.Long("createdfrom_id"), h.Str("createdfrom_name"),
            h.Str("createdby_name"), h.Str("created"), h.Str("modified"));

        var lines = linesTask.Result.Select(r => new TransactionLine(
            r.Int("line"), r.Str("item_name"), r.Str("itemtype"), r.Str("memo"), r.Dec("quantity"), r.DecOrNull("rate"),
            r.Dec("amount"), r.Str("location_name"), r.DecOrNull("quantityshiprecv"), r.DecOrNull("quantitybilled"))).ToList();

        var related = relatedTask.Result
            .GroupBy(r => (Dir: r.Str("direction"), Id: r.Long("id")))
            .Select(g =>
            {
                var first = g.First();
                var linkTypes = string.Join(", ", g.Select(x => LinkTypeName(x.Str("linktype"))).Distinct());
                var relation = (g.Key.Dir == "previous" ? "Source · " : "Downstream · ") + linkTypes;
                return new RelatedTransaction(g.Key.Id, first.Str("tranid"), first.Str("type_name"), StripPrefix(first.Str("status_name")),
                    first.Date("trandate"), g.Sum(x => x.Dec("amount")), relation);
            })
            .OrderBy(r => r.Date).ThenBy(r => r.Id).ToList();

        return new TransactionDetail(header, lines, related);
    }

    private static string LinkTypeName(string code) => code switch
    {
        "OrdBill" => "Billing",
        "ShipRcpt" => "Fulfillment / Receipt",
        "Payment" => "Payment",
        "OrdRvCom" => "Revenue commitment",
        "RetnAuth" or "RtnAuth" => "Return",
        "SaleRet" => "Return credit",
        "PurchRet" => "Vendor return",
        "DropShip" => "Drop ship",
        "SpecOrd" => "Special order",
        "TOrdShip" or "TOrdRcpt" => "Transfer",
        "WOBuild" => "Work order build",
        "Deposit" => "Deposit",
        "" => "Link",
        _ => code,
    };

    // ---------------------------------------------------------------- aging

    public async Task<(AgingRow Totals, IReadOnlyList<AgingRow> Rows)> GetAgingAsync(bool receivables, int? subsidiaryId, int top = 100, CancellationToken ct = default)
    {
        var types = receivables ? "'CustInvc'" : "'VendBill'";
        var asOf = Today;
        var totalsTask = q.AllAsync(QueryFactory.AgingTotals(types, asOf, subsidiaryId), ct: ct);
        var rowsTask = q.PageAsync(QueryFactory.AgingByEntity(types, asOf, subsidiaryId), top, 0, ct);
        await Task.WhenAll(totalsTask, rowsTask);

        static AgingRow Map(SuiteQlRow r, long? id, string name) =>
            new(id, name, r.Dec("b0"), r.Dec("b1"), r.Dec("b2"), r.Dec("b3"), r.Dec("b4"));

        var t = totalsTask.Result.FirstOrDefault();
        var totals = t is null ? new AgingRow(null, "Total", 0, 0, 0, 0, 0) : Map(t, null, "Total");
        var rows = rowsTask.Result.Rows.Select(r => Map(r, r.Long("id"), r.Str("name", "(no name)"))).ToList();
        return (totals, rows);
    }

    // ---------------------------------------------------------------- inventory

    public async Task<PagedResult<StockRow>> GetStockAsync(InventoryFilter f, CancellationToken ct = default)
    {
        var size = Math.Clamp(f.PageSize, 10, 200);
        var page = await q.PageAsync(QueryFactory.Stock(f), size, f.Page * size, ct);
        var items = page.Rows.Select(r => new StockRow(
            r.Long("id"), r.Str("itemid"), r.Str("displayname"), r.Str("itemtype"), r.Str("location_name"),
            r.Dec("quantityonhand"), r.Dec("quantityavailable"), r.Dec("quantitycommitted"), r.Dec("quantityonorder"),
            r.DecOrNull("reorderpoint"), r.Dec("onhandvaluemli"))).ToList();
        return new PagedResult<StockRow>(items, page.TotalResults, f.Page, size);
    }

    public async Task<IReadOnlyList<LocationStock>> GetStockByLocationAsync(CancellationToken ct = default)
    {
        var rows = await q.AllAsync(QueryFactory.StockByLocation(), ct: ct);
        return rows.Select(r => new LocationStock(r["id"] is null ? null : r.Long("id"), r.Str("name", "(no location)"),
            r.Long("items"), r.Dec("onhand"), r.Dec("value"))).ToList();
    }

    public async Task<long> GetLowStockCountAsync(CancellationToken ct = default) =>
        (await q.AllAsync(QueryFactory.LowStockCount(), ct: ct)).FirstOrDefault()?.Long("cnt") ?? 0;

    public async Task<IReadOnlyList<(string Name, long Count)>> GetItemTypeCountsAsync(CancellationToken ct = default) =>
        (await q.AllAsync(QueryFactory.ItemTypeCounts(), ct: ct)).Select(r => (r.Str("name", "(none)"), r.Long("cnt"))).ToList();

    // ---------------------------------------------------------------- lookups

    public async Task<IReadOnlyList<LookupItem>> GetSubsidiariesAsync(CancellationToken ct = default) =>
        (await q.AllAsync(QueryFactory.Subsidiaries(), ct: ct)).Select(r => new LookupItem(r.Long("id"), r.Str("name"))).ToList();

    public async Task<IReadOnlyList<LookupItem>> GetLocationsAsync(CancellationToken ct = default) =>
        (await q.AllAsync(QueryFactory.Locations(), ct: ct)).Select(r => new LookupItem(r.Long("id"), r.Str("name"))).ToList();

    /// <summary>"Sales Order : Billed" → "Billed".</summary>
    public static string StripPrefix(string status)
    {
        var i = status.IndexOf(" : ", StringComparison.Ordinal);
        return i >= 0 ? status[(i + 3)..] : status;
    }
}
