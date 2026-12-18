using Microsoft.AspNetCore.Components;
using NetSuiteDashboard.Services;

namespace NetSuiteDashboard.Components.Shared;

/// <summary>
/// Base for data pages: loading/error state, cancellation of superseded loads,
/// and automatic reload when the shared filter changes or the user clicks Refresh.
/// </summary>
public abstract class DashboardPage : ComponentBase, IDisposable
{
    [Inject] protected FilterState State { get; set; } = default!;
    [Inject] protected DashboardService Svc { get; set; } = default!;

    protected bool Loading { get; private set; } = true;
    protected Exception? Error { get; private set; }

    private CancellationTokenSource? _cts;

    protected abstract Task LoadAsync(CancellationToken ct);

    /// <summary>Pages that react to the shared date/subsidiary filter return true.</summary>
    protected virtual bool UsesSharedFilter => true;

    protected override void OnInitialized()
    {
        if (UsesSharedFilter) State.Changed += OnStateChanged;
        State.RefreshRequested += OnStateChanged;
    }

    protected override Task OnParametersSetAsync() => ReloadAsync();

    private void OnStateChanged() => _ = InvokeAsync(ReloadAsync);

    protected async Task ReloadAsync()
    {
        _cts?.Cancel();
        var cts = _cts = new CancellationTokenSource();
        Loading = true;
        Error = null;
        StateHasChanged();
        try
        {
            await LoadAsync(cts.Token);
        }
        catch (OperationCanceledException) when (cts.IsCancellationRequested)
        {
            return; // a newer load replaced this one
        }
        catch (Exception ex)
        {
            Error = ex;
        }
        if (!cts.IsCancellationRequested)
        {
            Loading = false;
            StateHasChanged();
        }
    }

    public virtual void Dispose()
    {
        State.Changed -= OnStateChanged;
        State.RefreshRequested -= OnStateChanged;
        _cts?.Cancel();
        GC.SuppressFinalize(this);
    }
}
