using System.Text;
using NetSuiteDashboard.Modules;
using NetSuiteDashboard.NetSuite;

namespace NetSuiteDashboard.Services;

/// <summary>
/// Builds every SuiteQL statement the dashboard runs. Pure functions: no I/O, so the SQL can be
/// printed (dotnet run -- --dump-sql) and pasted into NetSuite to check it against your account.
///
/// Conventions
///  * t  = transaction, ml = its main line (transactionline.mainline = 'T', carries subsidiary/location).
///  * Amounts are shown as positive magnitudes: NetSuite stores credits/AP with negative signs.
///  * "Amount" in summaries is in base currency (foreigntotal * exchangerate); list rows show the transaction currency.
///  * Dates are selected with TO_CHAR(…, 'YYYY-MM-DD') so parsing never depends on the role's date preference.
/// </summary>
public static class QueryFactory
{
    private const string From =
        "FROM transaction t JOIN transactionline ml ON ml.transaction = t.id AND ml.mainline = 'T'";

    private const string BaseAmount = "ABS(NVL(t.foreigntotal, 0) * NVL(t.exchangerate, 1))";

    private static string OpenBase(ModuleDefinition m) =>
        m.HasOpenBalance ? $"ABS(NVL(t.{m.OpenAmountField}, 0) * NVL(t.exchangerate, 1))" : "0";

    private static string OpenForeign(ModuleDefinition m) =>
        m.HasOpenBalance ? $"ABS(NVL(t.{m.OpenAmountField}, 0))" : "0";

    // ------------------------------------------------------------------ filters

    public static string Where(ModuleDefinition m, DashboardFilter f, bool includeStatus = true) =>
        "WHERE (" + m.Filter + ")" + CommonConditions(f, includeStatus);

    private static string CommonConditions(DashboardFilter f, bool includeStatus)
    {
        var sb = new StringBuilder();
        sb.Append($" AND t.trandate BETWEEN {Sql.Date(f.From)} AND {Sql.Date(f.To)}");
        sb.Append(" AND t.voided = 'F'");
        if (f.SubsidiaryId is int sub) sb.Append($" AND ml.subsidiary = {Sql.Int(sub)}");
        if (includeStatus && Sql.StatusCode(f.Status) is { } status) sb.Append($" AND t.status = {status}");
        if (!string.IsNullOrWhiteSpace(f.Search))
        {
            var like = Sql.LikeContains(f.Search);
            sb.Append($" AND (UPPER(t.tranid) LIKE {like} OR UPPER(BUILTIN.DF(t.entity)) LIKE {like} OR UPPER(t.otherrefnum) LIKE {like})");
        }
        return sb.ToString();
    }

    // ------------------------------------------------------------------ overview (all modules in one call)

    private static string ModuleCase(IReadOnlyList<ModuleDefinition> modules)
    {
        var sb = new StringBuilder("CASE");
        foreach (var m in modules) sb.Append($" WHEN ({m.Filter}) THEN {Sql.Str(m.Key)}");
        return sb.Append(" END").ToString();
    }

    private static string AnyModule(IReadOnlyList<ModuleDefinition> modules) =>
        "(" + string.Join(" OR ", modules.Select(m => $"({m.Filter})")) + ")";

    /// <summary>Count, base amount and open balance for every module, in one query.</summary>
    public static string OverviewSummary(IReadOnlyList<ModuleDefinition> modules, DashboardFilter f)
    {
        var key = ModuleCase(modules);
        var openCase = new StringBuilder("CASE");
        foreach (var m in modules.Where(m => m.HasOpenBalance))
            openCase.Append($" WHEN ({m.Filter}) THEN {OpenBase(m)}");
        openCase.Append(" ELSE 0 END");

        return $"SELECT {key} AS module_key, COUNT(t.id) AS cnt, SUM({BaseAmount}) AS amt, SUM({openCase}) AS open_amt " +
               $"{From} WHERE {AnyModule(modules)}{CommonConditions(f with { Status = null, Search = null }, false)} " +
               $"GROUP BY {key}";
    }

    /// <summary>Monthly count and base amount for several modules (one series per module).</summary>
    public static string OverviewTrend(IReadOnlyList<ModuleDefinition> modules, DashboardFilter f)
    {
        var key = ModuleCase(modules);
        return $"SELECT {key} AS module_key, TO_CHAR(t.trandate, 'YYYY-MM') AS period, COUNT(t.id) AS cnt, SUM({BaseAmount}) AS amt " +
               $"{From} WHERE {AnyModule(modules)}{CommonConditions(f with { Status = null, Search = null }, false)} " +
               $"GROUP BY {key}, TO_CHAR(t.trandate, 'YYYY-MM') ORDER BY period";
    }

    // ------------------------------------------------------------------ one module

    public static string Summary(ModuleDefinition m, DashboardFilter f) =>
        $"SELECT COUNT(t.id) AS cnt, SUM({BaseAmount}) AS amt, SUM({OpenBase(m)}) AS open_amt {From} {Where(m, f)}";

    /// <summary>Status breakdown ignores the status filter so every slice stays visible.</summary>
    public static string StatusBreakdown(ModuleDefinition m, DashboardFilter f) =>
        $"SELECT t.status AS code, BUILTIN.DF(t.status) AS name, COUNT(t.id) AS cnt, SUM({BaseAmount}) AS amt " +
        $"{From} {Where(m, f, includeStatus: false)} GROUP BY t.status, BUILTIN.DF(t.status) ORDER BY cnt DESC";

    public static string MonthlyTrend(ModuleDefinition m, DashboardFilter f) =>
        $"SELECT TO_CHAR(t.trandate, 'YYYY-MM') AS period, COUNT(t.id) AS cnt, SUM({BaseAmount}) AS amt " +
        $"{From} {Where(m, f)} GROUP BY TO_CHAR(t.trandate, 'YYYY-MM') ORDER BY period";

    /// <summary>Top customers / vendors. Run with limit = N.</summary>
    public static string TopCounterparties(ModuleDefinition m, DashboardFilter f) =>
        $"SELECT t.entity AS id, BUILTIN.DF(t.entity) AS name, COUNT(t.id) AS cnt, SUM({BaseAmount}) AS amt, SUM({OpenBase(m)}) AS open_amt " +
        $"{From} {Where(m, f)} AND t.entity IS NOT NULL GROUP BY t.entity, BUILTIN.DF(t.entity) ORDER BY amt DESC";

    public static string List(ModuleDefinition m, ListRequest r)
    {
        var dir = r.Descending ? "DESC" : "ASC";
        var order = r.Sort switch
        {
            SortColumn.Number => $"t.tranid {dir}",
            SortColumn.Counterparty => $"BUILTIN.DF(t.entity) {dir}",
            SortColumn.Status => $"BUILTIN.DF(t.status) {dir}",
            SortColumn.Amount => $"ABS(NVL(t.foreigntotal, 0)) {dir}",
            _ => $"t.trandate {dir}",
        };
        return "SELECT t.id, t.tranid, TO_CHAR(t.trandate, 'YYYY-MM-DD') AS trandate, t.status AS status_code, " +
               "BUILTIN.DF(t.status) AS status_name, BUILTIN.DF(t.entity) AS entity_name, BUILTIN.DF(ml.subsidiary) AS subsidiary_name, " +
               $"BUILTIN.DF(t.currency) AS currency_name, ABS(NVL(t.foreigntotal, 0)) AS amount, {OpenForeign(m)} AS open_amount, " +
               "TO_CHAR(t.duedate, 'YYYY-MM-DD') AS duedate, t.memo, t.otherrefnum " +
               $"{From} {Where(m, r.Filter)} ORDER BY {order}, t.id {dir}";
    }

    /// <summary>Same columns as <see cref="List"/>, used for CSV export.</summary>
    public static string Export(ModuleDefinition m, DashboardFilter f) => List(m, new ListRequest(f));

    // ------------------------------------------------------------------ transaction detail

    public static string Header(long id) =>
        "SELECT t.id, t.tranid, t.type, BUILTIN.DF(t.type) AS type_name, BUILTIN.DF(t.status) AS status_name, " +
        "TO_CHAR(t.trandate, 'YYYY-MM-DD') AS trandate, TO_CHAR(t.duedate, 'YYYY-MM-DD') AS duedate, TO_CHAR(t.shipdate, 'YYYY-MM-DD') AS shipdate, " +
        "BUILTIN.DF(t.entity) AS entity_name, BUILTIN.DF(ml.subsidiary) AS subsidiary_name, BUILTIN.DF(ml.location) AS location_name, " +
        "BUILTIN.DF(ml.department) AS department_name, BUILTIN.DF(t.currency) AS currency_name, t.exchangerate, " +
        "ABS(NVL(t.foreigntotal, 0)) AS total, ABS(NVL(t.foreignamountunpaid, 0)) AS open_amount, BUILTIN.DF(t.terms) AS terms_name, " +
        "BUILTIN.DF(t.customform) AS form_name, t.memo, t.otherrefnum, BUILTIN.DF(t.shipmethod) AS shipmethod_name, " +
        "ml.createdfrom AS createdfrom_id, BUILTIN.DF(ml.createdfrom) AS createdfrom_name, BUILTIN.DF(t.createdby) AS createdby_name, " +
        "TO_CHAR(t.createddate, 'YYYY-MM-DD HH24:MI') AS created, TO_CHAR(t.lastmodifieddate, 'YYYY-MM-DD HH24:MI') AS modified " +
        $"{From} WHERE t.id = {Sql.Int(id)}";

    public static string Lines(long id) =>
        "SELECT tl.linesequencenumber AS line, BUILTIN.DF(tl.item) AS item_name, tl.itemtype, tl.memo, " +
        "ABS(NVL(tl.quantity, 0)) AS quantity, tl.rate, ABS(NVL(tl.foreignamount, 0)) AS amount, BUILTIN.DF(tl.location) AS location_name, " +
        "tl.quantityshiprecv, tl.quantitybilled " +
        $"FROM transactionline tl WHERE tl.transaction = {Sql.Int(id)} AND tl.mainline = 'F' AND tl.taxline = 'F' " +
        "AND NVL(tl.iscogs, 'F') = 'F' ORDER BY tl.linesequencenumber";

    /// <summary>
    /// Every linked transaction in both directions (order → fulfillment → invoice → payment, RA → receipt → credit…),
    /// from the PreviousTransactionLineLink table. One row per (direction, transaction, link type).
    /// </summary>
    public static string Related(long id)
    {
        string Side(string dir, string joinCol, string whereCol) =>
            $"SELECT '{dir}' AS direction, t.id, t.tranid, BUILTIN.DF(t.type) AS type_name, BUILTIN.DF(t.status) AS status_name, " +
            "TO_CHAR(t.trandate, 'YYYY-MM-DD') AS trandate, l.linktype, SUM(ABS(NVL(l.foreignamount, 0))) AS amount " +
            $"FROM PreviousTransactionLineLink l JOIN transaction t ON t.id = l.{joinCol} WHERE l.{whereCol} = {Sql.Int(id)} " +
            "GROUP BY t.id, t.tranid, BUILTIN.DF(t.type), BUILTIN.DF(t.status), TO_CHAR(t.trandate, 'YYYY-MM-DD'), l.linktype";
        return Side("previous", "previousdoc", "nextdoc") + " UNION ALL " + Side("next", "nextdoc", "previousdoc");
    }

    // ------------------------------------------------------------------ aging

    private static string Bucket(string open, DateOnly asOf, string condition) =>
        $"SUM(CASE WHEN {condition.Replace("{d}", $"({Sql.Date(asOf)} - t.duedate)")} THEN {open} ELSE 0 END)";

    private static string AgingColumns(DateOnly asOf)
    {
        const string open = "ABS(NVL(t.foreignamountunpaid, 0) * NVL(t.exchangerate, 1))";
        return string.Join(", ",
            Bucket(open, asOf, "t.duedate IS NULL OR {d} <= 0") + " AS b0",
            Bucket(open, asOf, "{d} BETWEEN 1 AND 30") + " AS b1",
            Bucket(open, asOf, "{d} BETWEEN 31 AND 60") + " AS b2",
            Bucket(open, asOf, "{d} BETWEEN 61 AND 90") + " AS b3",
            Bucket(open, asOf, "{d} > 90") + " AS b4");
    }

    // Aging scans every open document (no date window), so the main-line join is added only
    // when a subsidiary filter needs it: joining all open invoices to their lines is slow.
    private static string AgingFromWhere(string types, int? subsidiaryId) =>
        (subsidiaryId is int s ? $"{From} WHERE ml.subsidiary = {Sql.Int(s)} AND " : "FROM transaction t WHERE ") +
        $"t.type IN ({types}) AND t.foreignamountunpaid <> 0 AND t.voided = 'F'";

    /// <summary>Aging by counterparty, largest balance first. types e.g. "'CustInvc'" or "'VendBill'".</summary>
    public static string AgingByEntity(string types, DateOnly asOf, int? subsidiaryId) =>
        $"SELECT t.entity AS id, BUILTIN.DF(t.entity) AS name, {AgingColumns(asOf)} {AgingFromWhere(types, subsidiaryId)} " +
        "GROUP BY t.entity, BUILTIN.DF(t.entity) ORDER BY SUM(ABS(NVL(t.foreignamountunpaid, 0) * NVL(t.exchangerate, 1))) DESC";

    public static string AgingTotals(string types, DateOnly asOf, int? subsidiaryId) =>
        $"SELECT {AgingColumns(asOf)} {AgingFromWhere(types, subsidiaryId)}";

    // ------------------------------------------------------------------ inventory

    private static string StockWhere(InventoryFilter f)
    {
        var sb = new StringBuilder("WHERE i.isinactive = 'F' AND NVL(ail.quantityonhand, 0) <> 0");
        if (f.LocationId is long loc) sb.Append($" AND ail.location = {Sql.Int(loc)}");
        if (f.LowStockOnly) sb.Append(" AND ail.reorderpoint IS NOT NULL AND NVL(ail.quantityavailable, 0) <= ail.reorderpoint");
        if (!string.IsNullOrWhiteSpace(f.Search))
        {
            var like = Sql.LikeContains(f.Search);
            sb.Append($" AND (UPPER(i.itemid) LIKE {like} OR UPPER(i.displayname) LIKE {like})");
        }
        return sb.ToString();
    }

    public static string Stock(InventoryFilter f) =>
        "SELECT i.id, i.itemid, i.displayname, BUILTIN.DF(i.itemtype) AS itemtype, BUILTIN.DF(ail.location) AS location_name, " +
        "ail.quantityonhand, ail.quantityavailable, ail.quantitycommitted, ail.quantityonorder, ail.reorderpoint, ail.onhandvaluemli " +
        $"FROM aggregateitemlocation ail JOIN item i ON i.id = ail.item {StockWhere(f)} ORDER BY ail.onhandvaluemli DESC NULLS LAST, i.id";

    public static string StockByLocation() =>
        "SELECT ail.location AS id, BUILTIN.DF(ail.location) AS name, COUNT(ail.item) AS items, " +
        "SUM(ail.quantityonhand) AS onhand, SUM(ail.onhandvaluemli) AS value " +
        "FROM aggregateitemlocation ail JOIN item i ON i.id = ail.item WHERE i.isinactive = 'F' AND NVL(ail.quantityonhand, 0) <> 0 " +
        "GROUP BY ail.location, BUILTIN.DF(ail.location) ORDER BY value DESC NULLS LAST";

    public static string LowStockCount() =>
        "SELECT COUNT(ail.item) AS cnt FROM aggregateitemlocation ail JOIN item i ON i.id = ail.item " +
        "WHERE i.isinactive = 'F' AND ail.reorderpoint IS NOT NULL AND NVL(ail.quantityavailable, 0) <= ail.reorderpoint";

    public static string ItemTypeCounts() =>
        "SELECT BUILTIN.DF(i.itemtype) AS name, COUNT(i.id) AS cnt FROM item i WHERE i.isinactive = 'F' " +
        "GROUP BY BUILTIN.DF(i.itemtype) ORDER BY cnt DESC";

    // ------------------------------------------------------------------ lookups

    public static string Subsidiaries() =>
        "SELECT s.id, s.name FROM subsidiary s WHERE s.isinactive = 'F' ORDER BY s.name";

    public static string Locations() =>
        "SELECT l.id, l.name FROM location l WHERE l.isinactive = 'F' ORDER BY l.name";

    public static string Ping() => "SELECT COUNT(*) AS cnt FROM subsidiary";
}
