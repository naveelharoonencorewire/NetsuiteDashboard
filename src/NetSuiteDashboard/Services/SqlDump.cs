using NetSuiteDashboard.Modules;

namespace NetSuiteDashboard.Services;

/// <summary>Prints the SuiteQL generated for a sample filter, so it can be checked in NetSuite's query tools.</summary>
public static class SqlDump
{
    public static void Print(ModuleCatalog catalog)
    {
        var f = DashboardFilter.LastDays(30);
        void Show(string title, string sql) => Console.WriteLine($"-- {title}\n{sql};\n");

        Show("Overview: all modules", QueryFactory.OverviewSummary(catalog.All, f));
        Show("Overview: monthly trend", QueryFactory.OverviewTrend(catalog.All.Take(3).ToList(), f));
        foreach (var m in catalog.All)
        {
            Show($"{m.Title}: summary", QueryFactory.Summary(m, f));
            Show($"{m.Title}: statuses", QueryFactory.StatusBreakdown(m, f));
            Show($"{m.Title}: monthly trend", QueryFactory.MonthlyTrend(m, f));
            Show($"{m.Title}: top counterparties", QueryFactory.TopCounterparties(m, f));
            Show($"{m.Title}: list", QueryFactory.List(m, new ListRequest(f with { Search = "acme" })));
        }
        Show("Detail: header", QueryFactory.Header(123));
        Show("Detail: lines", QueryFactory.Lines(123));
        Show("Detail: related", QueryFactory.Related(123));
        var today = DateOnly.FromDateTime(DateTime.Today);
        Show("AR aging by customer", QueryFactory.AgingByEntity("'CustInvc'", today, null));
        Show("AR aging totals", QueryFactory.AgingTotals("'CustInvc'", today, null));
        Show("AP aging by vendor", QueryFactory.AgingByEntity("'VendBill'", today, 1));
        Show("Stock", QueryFactory.Stock(new InventoryFilter(Search: "wire", LowStockOnly: true)));
        Show("Stock by location", QueryFactory.StockByLocation());
        Show("Low stock count", QueryFactory.LowStockCount());
        Show("Item types", QueryFactory.ItemTypeCounts());
        Show("Subsidiaries", QueryFactory.Subsidiaries());
        Show("Locations", QueryFactory.Locations());
    }
}
