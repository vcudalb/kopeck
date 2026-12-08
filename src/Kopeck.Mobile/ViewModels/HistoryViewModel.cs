using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using Kopeck.Contracts;
using Kopeck.Mobile.Services;
using Microsoft.Extensions.Logging;

namespace Kopeck.Mobile.ViewModels;

/// <summary>
/// The history of one expense, newest first: who added, changed or deleted it, when, and each value before → after.
/// Opened from the expense sheet's "History" link.
/// </summary>
public partial class HistoryViewModel(IExpensesApi expenses, AppState state, IDialogService dialogs, ILogger<HistoryViewModel> logger)
    : BudgetViewModel(state, dialogs, logger)
{
    public ObservableCollection<HistoryItem> Items { get; } = [];

    [ObservableProperty] private string _subject = "";
    [ObservableProperty] private string _subjectDetail = "";

    protected override async Task LoadAsync(CancellationToken ct)
    {
        if (State.HistoryExpense is not { } expense) return;
        Subject = expense.CategoryName;
        SubjectDetail = $"{CurrencyText.Format(expense.Amount, Currency)} · {expense.Date.ToString("d MMM yyyy", CultureInfo.CurrentCulture)}"
                        + (string.IsNullOrWhiteSpace(expense.Note) ? "" : $" · {expense.Note}");

        var history = await expenses.HistoryAsync(BudgetId, expense.Id, ct);
        Items.ReplaceWith(history.Select(ToItem));
    }

    private HistoryItem ToItem(EntryChangeDto change)
    {
        var (heading, accent) = change.Action switch
        {
            EntryAction.Created => ("Added", Color.FromArgb("#2E7D32")),
            EntryAction.Updated => ("Edited", Color.FromArgb("#C27C00")),
            _ => ("Deleted", Color.FromArgb("#C62828")),
        };
        var lines = change.Action switch
        {
            EntryAction.Updated => HistoryText.ChangeLines(change.Changes, Currency),
            EntryAction.Created when change.Changes.Count == 0 => ["Added before history was kept, so the values aren't known."],
            EntryAction.Created => change.Changes.Select(c => $"{c.Field}: {HistoryText.Show(c.Field, c.New, Currency)}"),
            _ => change.Changes.Select(c => $"{c.Field}: {HistoryText.Show(c.Field, c.Old, Currency)}"),
        };
        return new HistoryItem(heading, "by " + AuditText.By(change.By, change.At), string.Join("\n", lines), accent);
    }
}
