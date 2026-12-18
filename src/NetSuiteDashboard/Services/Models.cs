namespace NetSuiteDashboard.Services;

public sealed record DashboardFilter
{
    public DateOnly From { get; init; }
    public DateOnly To { get; init; }
    public int? SubsidiaryId { get; init; }
    public string? Status { get; init; }
    public string? Search { get; init; }

    public static DashboardFilter LastDays(int days, TimeProvider? time = null)
    {
        var today = DateOnly.FromDateTime((time ?? TimeProvider.System).GetLocalNow().Date);
        return new DashboardFilter { From = today.AddDays(-days + 1), To = today };
    }

    public static DashboardFilter YearToDate(TimeProvider? time = null)
    {
        var today = DateOnly.FromDateTime((time ?? TimeProvider.System).GetLocalNow().Date);
        return new DashboardFilter { From = new DateOnly(today.Year, 1, 1), To = today };
    }
}

public enum SortColumn { Date, Number, Counterparty, Status, Amount }

public sealed record ListRequest(DashboardFilter Filter, int Page = 0, int PageSize = 50, SortColumn Sort = SortColumn.Date, bool Descending = true);

public sealed record ModuleSummary(string ModuleKey, long Count, decimal Amount, decimal OpenAmount);

public sealed record StatusSlice(string Code, string Name, long Count, decimal Amount);

public sealed record TrendPoint(string Period, long Count, decimal Amount);

public sealed record SeriesPoint(string Series, string Period, long Count, decimal Amount);

public sealed record CounterpartyTotal(long? Id, string Name, long Count, decimal Amount, decimal OpenAmount);

public sealed record TransactionRow(
    long Id, string Number, DateOnly? Date, string StatusCode, string Status, string Counterparty,
    string Subsidiary, string Currency, decimal Amount, decimal OpenAmount, DateOnly? DueDate, string Memo, string OtherRef);

public sealed record PagedResult<T>(IReadOnlyList<T> Items, int Total, int Page, int PageSize)
{
    public int PageCount => PageSize == 0 ? 0 : (int)Math.Ceiling(Total / (double)PageSize);
}

public sealed record TransactionHeader(
    long Id, string Number, string Type, string TypeName, string Status, DateOnly? Date, DateOnly? DueDate, DateOnly? ShipDate,
    string Counterparty, string Subsidiary, string Location, string Department, string Currency, decimal ExchangeRate,
    decimal Total, decimal OpenAmount, string Terms, string Form, string Memo, string OtherRef, string ShipMethod,
    long? CreatedFromId, string CreatedFrom, string CreatedBy, string CreatedDate, string LastModified);

public sealed record TransactionLine(
    int Line, string Item, string ItemType, string Description, decimal Quantity, decimal? Rate, decimal Amount,
    string Location, decimal? QuantityFulfilled, decimal? QuantityBilled);

public sealed record RelatedTransaction(long Id, string Number, string Type, string Status, DateOnly? Date, decimal Amount, string Relation);

public sealed record TransactionDetail(TransactionHeader Header, IReadOnlyList<TransactionLine> Lines, IReadOnlyList<RelatedTransaction> Related);

public sealed record AgingRow(long? Id, string Name, decimal Current, decimal Days1To30, decimal Days31To60, decimal Days61To90, decimal Over90)
{
    public decimal Total => Current + Days1To30 + Days31To60 + Days61To90 + Over90;
}

public sealed record StockRow(long Id, string ItemCode, string Name, string ItemType, string Location,
    decimal OnHand, decimal Available, decimal Committed, decimal OnOrder, decimal? ReorderPoint, decimal Value);

public sealed record LocationStock(long? Id, string Location, long Items, decimal OnHand, decimal Value);

public sealed record LookupItem(long Id, string Name);

public sealed record InventoryFilter(long? LocationId = null, string? Search = null, bool LowStockOnly = false, int Page = 0, int PageSize = 50);
