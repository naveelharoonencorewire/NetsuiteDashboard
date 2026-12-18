namespace NetSuiteDashboard.Services;

/// <summary>
/// Per-user (per circuit) filter that carries the date range and subsidiary across pages,
/// and tells open pages when the user clicks "Refresh data".
/// </summary>
public sealed class FilterState
{
    public DashboardFilter Filter { get; private set; } = DashboardFilter.YearToDate();

    /// <summary>Preset key shown as selected: 30d, 90d, ytd, 12m or custom.</summary>
    public string Preset { get; private set; } = "ytd";

    public event Action? Changed;
    public event Action? RefreshRequested;

    public void Set(DashboardFilter filter, string preset)
    {
        // Status and search belong to one module page, not to the shared state.
        Filter = filter with { Status = null, Search = null };
        Preset = preset;
        Changed?.Invoke();
    }

    public void NotifyRefresh() => RefreshRequested?.Invoke();
}
