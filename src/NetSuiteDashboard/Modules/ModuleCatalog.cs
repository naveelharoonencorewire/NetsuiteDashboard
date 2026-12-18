using Microsoft.Extensions.Options;

namespace NetSuiteDashboard.Modules;

public static class ModuleGroups
{
    public const string OrderToCash = "Order to Cash";
    public const string ProcureToPay = "Procure to Pay";
    public const string Inventory = "Inventory & Manufacturing";
    public static readonly string[] All = [OrderToCash, ProcureToPay, Inventory];
}

/// <summary>
/// The list of transaction modules shown on the dashboard. Built-in defaults cover the standard
/// NetSuite transaction types; appsettings "Modules" can override filters, hide modules or add new ones.
/// </summary>
public sealed class ModuleCatalog
{
    private readonly IReadOnlyList<ModuleDefinition> _modules;
    private readonly Dictionary<string, ModuleDefinition> _byKey;

    public ModuleCatalog(IOptions<ModuleOptions> options)
    {
        var o = options.Value;
        var list = Defaults().ToDictionary(m => m.Key, StringComparer.OrdinalIgnoreCase);

        foreach (var (key, cfg) in o.Overrides)
            if (list.TryGetValue(key, out var existing))
                list[key] = Apply(existing, cfg);

        foreach (var cfg in o.Additional)
        {
            if (string.IsNullOrWhiteSpace(cfg.Key) || string.IsNullOrWhiteSpace(cfg.Filter)) continue;
            var baseDef = new ModuleDefinition
            {
                Key = cfg.Key!, Title = cfg.Title ?? cfg.Key!, Group = cfg.Group ?? ModuleGroups.OrderToCash,
                Filter = cfg.Filter!, Order = 500,
            };
            list[cfg.Key!] = Apply(baseDef, cfg);
        }

        foreach (var key in o.Disabled) list.Remove(key);

        _modules = list.Values.OrderBy(m => Array.IndexOf(ModuleGroups.All, m.Group) is var i && i < 0 ? 99 : i)
                              .ThenBy(m => m.Order).ToList();
        _byKey = _modules.ToDictionary(m => m.Key, StringComparer.OrdinalIgnoreCase);
    }

    public IReadOnlyList<ModuleDefinition> All => _modules;

    public ModuleDefinition? Find(string key) => _byKey.GetValueOrDefault(key);

    public IEnumerable<IGrouping<string, ModuleDefinition>> Grouped() => _modules.GroupBy(m => m.Group);

    private static ModuleDefinition Apply(ModuleDefinition d, ModuleConfig c) => d with
    {
        Title = c.Title ?? d.Title,
        Group = c.Group ?? d.Group,
        Filter = c.Filter ?? d.Filter,
        Counterparty = c.Counterparty ?? d.Counterparty,
        HasAmount = c.HasAmount ?? d.HasAmount,
        HasOpenBalance = c.HasOpenBalance ?? d.HasOpenBalance,
        HasDueDate = c.HasDueDate ?? d.HasDueDate,
        OpenAmountField = c.OpenAmountField is { } f && System.Text.RegularExpressions.Regex.IsMatch(f, "^[a-z_]+$") ? f : d.OpenAmountField,
        Description = c.Description ?? d.Description,
        UiPath = c.UiPath ?? d.UiPath,
        Order = c.Order ?? d.Order,
    };

    private static IEnumerable<ModuleDefinition> Defaults()
    {
        const string o2c = ModuleGroups.OrderToCash, p2p = ModuleGroups.ProcureToPay, inv = ModuleGroups.Inventory;
        var n = 0;
        ModuleDefinition M(string key, string title, string group, string type, string ui,
            CounterpartyKind cp = CounterpartyKind.Customer, bool open = false, bool due = false, bool amount = true, string? desc = null) =>
            new()
            {
                Key = key, Title = title, Group = group, Filter = $"t.type = '{type}'", UiPath = $"accounting/transactions/{ui}.nl",
                Counterparty = cp, HasOpenBalance = open, HasDueDate = due, HasAmount = amount, Description = desc, Order = n++ * 10,
            };

        // ---- Order to Cash ----
        yield return M("estimates", "Estimates / Quotes", o2c, "Estimate", "estimate");
        yield return M("sales-orders", "Sales Orders", o2c, "SalesOrd", "salesord");
        yield return M("item-fulfillments", "Item Fulfillments", o2c, "ItemShip", "itemship", amount: false);
        yield return M("invoices", "Invoices", o2c, "CustInvc", "custinvc", open: true, due: true);
        yield return M("cash-sales", "Cash Sales", o2c, "CashSale", "cashsale");
        // NetSuite has no native debit memo. Most accounts use an invoice form (or a custom transaction type).
        // Point this at yours in appsettings: Modules:Overrides:debit-memos:Filter.
        yield return M("debit-memos", "Debit Memos", o2c, "CustInvc", "custinvc", open: true, due: true,
            desc: "Configure Modules:Overrides:debit-memos:Filter to match your debit memo form or custom transaction.") with
            { Filter = "t.type = 'CustInvc' AND 1 = 0" };
        yield return M("return-authorizations", "Return Authorizations", o2c, "RtnAuth", "rtnauth");
        yield return M("credit-memos", "Credit Memos", o2c, "CustCred", "custcred", open: true);
        yield return M("customer-payments", "Customer Payments", o2c, "CustPymt", "custpymt", open: true) with
            { OpenAmountField = "foreignpaymentamountunused" };
        yield return M("customer-deposits", "Customer Deposits", o2c, "CustDep", "custdep");
        yield return M("customer-refunds", "Customer Refunds", o2c, "CustRfnd", "custrfnd");

        // ---- Procure to Pay ----
        yield return M("purchase-orders", "Purchase Orders", p2p, "PurchOrd", "purchord", CounterpartyKind.Vendor);
        yield return M("item-receipts", "Item Receipts", p2p, "ItemRcpt", "itemrcpt", CounterpartyKind.Vendor);
        yield return M("vendor-bills", "Vendor Bills", p2p, "VendBill", "vendbill", CounterpartyKind.Vendor, open: true, due: true);
        yield return M("vendor-credits", "Vendor Credits", p2p, "VendCred", "vendcred", CounterpartyKind.Vendor, open: true);
        yield return M("vendor-payments", "Vendor Payments", p2p, "VendPymt", "vendpymt", CounterpartyKind.Vendor, open: true) with
            { OpenAmountField = "foreignpaymentamountunused" };
        yield return M("vendor-return-authorizations", "Vendor Return Authorizations", p2p, "VendAuth", "vendauth", CounterpartyKind.Vendor);
        yield return M("expense-reports", "Expense Reports", p2p, "ExpRept", "exprept", CounterpartyKind.Employee);

        // ---- Inventory & Manufacturing ----
        yield return M("inventory-adjustments", "Inventory Adjustments", inv, "InvAdjst", "invadjst", CounterpartyKind.None);
        yield return M("inventory-transfers", "Inventory Transfers", inv, "InvTrnfr", "invtrnfr", CounterpartyKind.None, amount: false);
        yield return M("transfer-orders", "Transfer Orders", inv, "TrnfrOrd", "trnfrord", CounterpartyKind.None);
        yield return M("work-orders", "Work Orders", inv, "WorkOrd", "workord", CounterpartyKind.None);
        yield return M("assembly-builds", "Assembly Builds", inv, "Build", "build", CounterpartyKind.None);
    }
}
