namespace Kopeck.Mobile.ViewModels;

/// <summary>
/// One step in a category's history: "Added" and the amount, the expense it concerns ("Christmas gift · for 7 Dec 2026",
/// the date only when it differs from the day of the action), who and when, and for an edit one line per changed value.
/// </summary>
public sealed record CategoryHistoryItem(string Heading, string AmountText, string ExpenseText, string ByText, string Lines, Color Accent)
{
    public bool HasLines => Lines.Length > 0;
    public bool HasExpenseText => ExpenseText.Length > 0;
}
