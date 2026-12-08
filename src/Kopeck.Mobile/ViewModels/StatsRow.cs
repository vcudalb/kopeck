namespace Kopeck.Mobile.ViewModels;

/// <summary>
/// One line of the Stats month table: category, planned, spent so far ("current") and how much of the plan is used.
/// PercentColor is the status colour (red when over plan); the total line has no colour dot.
/// </summary>
public sealed record StatsRow(string Name, Color? Color, string PlannedText, string CurrentText, string PercentText, Color PercentColor)
{
    public bool HasColor => Color is not null;
}
