namespace NetSuiteDashboard.Modules;

public enum CounterpartyKind { None, Customer, Vendor, Employee }

/// <summary>
/// One dashboard module = one kind of NetSuite transaction, identified by a SuiteQL filter on
/// the transaction table (alias <c>t</c>) and optionally its main line (alias <c>ml</c>).
/// </summary>
public sealed record ModuleDefinition
{
    public required string Key { get; init; }
    public required string Title { get; init; }
    public required string Group { get; init; }

    /// <summary>SuiteQL condition, e.g. <c>t.type = 'SalesOrd'</c>. Comes from code or appsettings, never from users.</summary>
    public required string Filter { get; init; }

    public CounterpartyKind Counterparty { get; init; } = CounterpartyKind.Customer;

    /// <summary>The record has a meaningful total amount.</summary>
    public bool HasAmount { get; init; } = true;

    /// <summary>The record carries an unpaid / unapplied balance (invoices, bills, credits…).</summary>
    public bool HasOpenBalance { get; init; }

    /// <summary>The record has a due date worth showing.</summary>
    public bool HasDueDate { get; init; }

    /// <summary>Transaction field holding the open balance: foreignamountunpaid for invoices/bills/credits,
    /// foreignpaymentamountunused for payments (the unapplied part).</summary>
    public string OpenAmountField { get; init; } = "foreignamountunpaid";

    public string? Description { get; init; }

    /// <summary>Path of the record in the NetSuite UI, used for "Open in NetSuite" links, e.g. accounting/transactions/salesord.nl.</summary>
    public string UiPath { get; init; } = "accounting/transactions/transaction.nl";

    public int Order { get; init; }
}

/// <summary>Bound from the "Modules" configuration section.</summary>
public sealed class ModuleOptions
{
    public const string Section = "Modules";

    /// <summary>Change an existing module, keyed by module key (e.g. "debit-memos").</summary>
    public Dictionary<string, ModuleConfig> Overrides { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Extra modules, e.g. a custom transaction type or a specific form.</summary>
    public List<ModuleConfig> Additional { get; set; } = [];

    /// <summary>Module keys to hide.</summary>
    public List<string> Disabled { get; set; } = [];
}

public sealed class ModuleConfig
{
    public string? Key { get; set; }
    public string? Title { get; set; }
    public string? Group { get; set; }
    public string? Filter { get; set; }
    public CounterpartyKind? Counterparty { get; set; }
    public bool? HasAmount { get; set; }
    public bool? HasOpenBalance { get; set; }
    public bool? HasDueDate { get; set; }
    public string? OpenAmountField { get; set; }
    public string? Description { get; set; }
    public string? UiPath { get; set; }
    public int? Order { get; set; }
}
