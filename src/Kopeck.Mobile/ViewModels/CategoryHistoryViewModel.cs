using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using Kopeck.Contracts;
using Kopeck.Mobile.Services;
using Microsoft.Extensions.Logging;

namespace Kopeck.Mobile.ViewModels;

/// <summary>
/// Everything that happened to one category's expenses, newest first: who added, changed, moved or deleted an expense,
/// when, how much, and for an edit each value before → after. Opened by tapping a category on the Overview.
/// </summary>
public partial class CategoryHistoryViewModel(ICategoriesApi categories, AppState state, IDialogService dialogs, ILogger<CategoryHistoryViewModel> logger)
    : BudgetViewModel(state, dialogs, logger)
{
    private static readonly Color Added = Color.FromArgb("#2E7D32");
    private static readonly Color Edited = Color.FromArgb("#C27C00");
    private static readonly Color Moved = Color.FromArgb("#1565C0");
    private static readonly Color Deleted = Color.FromArgb("#C62828");

    public ObservableCollection<CategoryHistoryItem> Items { get; } = [];

    [ObservableProperty] private string _subject = "";
    [ObservableProperty] private bool _isEmpty;

    protected override async Task LoadAsync(CancellationToken ct)
    {
        if (State.HistoryCategory is not { } category) return;
        Subject = category.Name;

        var history = await categories.HistoryAsync(BudgetId, category.Id, ct);
        Items.ReplaceWith(history.Select(h => ToItem(h, category.Name)));
        IsEmpty = Items.Count == 0;
    }

    private CategoryHistoryItem ToItem(CategoryChangeDto change, string categoryName)
    {
        var moved = change.Changes.FirstOrDefault(c => c.Field == "Category");
        var (heading, accent) = change.Action switch
        {
            EntryAction.Created => ("Added", Added),
            EntryAction.Deleted => ("Deleted", Deleted),
            _ when moved is not null => (moved.New == categoryName ? $"Moved here from {moved.Old}" : $"Moved to {moved.New}", Moved),
            _ => ("Edited", Edited),
        };

        // how much: what was added or deleted; for an edit, the expense's amount now
        var amount = change.Action switch
        {
            EntryAction.Created => Value(change, "Amount", c => c.New) ?? change.Amount,
            EntryAction.Deleted => Value(change, "Amount", c => c.Old) ?? change.Amount,
            _ => change.Amount,
        };

        // which expense: its note, and its booked date only when that is not the day of the action (already in the "by" line)
        var expense = string.Join(" · ", new[]
        {
            string.IsNullOrWhiteSpace(change.Note) ? null : change.Note,
            change.Date is { } d && d != AuditText.Day(change.At) ? "for " + d.ToString("d MMM yyyy", CultureInfo.CurrentCulture) : null,
        }.Where(s => s is not null));

        var lines = change.Action switch
        {
            EntryAction.Updated => HistoryText.ChangeLines(change.Changes.Where(c => c.Field != "Category"), Currency),
            EntryAction.Created when change.Changes.Count == 0 => ["Added before history was kept, so the original values aren't known."],
            _ => [],
        };

        return new CategoryHistoryItem(heading, amount is { } a ? CurrencyText.Format(a, Currency) : "", expense,
            "by " + AuditText.By(change.By, change.At), string.Join("\n", lines), accent);
    }

    private static decimal? Value(CategoryChangeDto change, string field, Func<FieldChangeDto, string?> pick) =>
        change.Changes.FirstOrDefault(c => c.Field == field) is { } f
        && decimal.TryParse(pick(f), NumberStyles.Number, CultureInfo.InvariantCulture, out var value) ? value : null;
}
