namespace NetSuiteDashboard.Components.Shared;

/// <param name="Label">Series name (legend + tooltip).</param>
/// <param name="Values">One value per label.</param>
/// <param name="Counts">Optional record counts shown in the tooltip.</param>
/// <param name="Slot">Fixed palette slot, so an entity keeps its color when other series are filtered out.</param>
public sealed record ChartSeries(string Label, IReadOnlyList<decimal> Values, IReadOnlyList<long>? Counts = null, int? Slot = null);
