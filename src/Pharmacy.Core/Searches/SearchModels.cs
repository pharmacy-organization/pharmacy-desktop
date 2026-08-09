namespace Pharmacy.Core.Searches;

/// <summary>One grouped row: every miss for a normalized term in the window. Port of the DataTable columns <c>SearchInsightController::index()</c> maps.</summary>
public sealed record SearchTermRow(string Term, string NormalizedTerm, int Searches, DateTime LastSearched);

/// <summary>Headline figures for the selected period.</summary>
public sealed record SearchSummary(int Total, int Distinct);
