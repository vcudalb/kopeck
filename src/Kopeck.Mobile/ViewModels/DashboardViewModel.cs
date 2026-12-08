using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Kopeck.Contracts;
using Kopeck.Mobile.Services;
using Microsoft.Extensions.Logging;

namespace Kopeck.Mobile.ViewModels;

/// <summary>
/// The month at a glance: what is left (income − spent − saved) in the budget currency, plan vs real per category,
/// income per stream and money saved per pot. Amounts in other currencies are listed separately, never converted.
/// </summary>
public partial class DashboardViewModel(IBudgetsApi budgets, AppState state, INavigationService nav, IDialogService dialogs, ILogger<DashboardViewModel> logger)
    : BudgetViewModel(state, dialogs, logger)
{
    public ObservableCollection<CategoryRow> Rows { get; } = [];
    public ObservableCollection<AmountRow> Streams { get; } = [];
    public ObservableCollection<AmountRow> Savings { get; } = [];

    [ObservableProperty] private string _netText = "";
    [ObservableProperty] private string _netCaption = "";
    [ObservableProperty] private string _otherCurrenciesText = "";
    [ObservableProperty] private bool _hasOtherCurrencies;
    [ObservableProperty] private string _incomeText = "";
    [ObservableProperty] private string _plannedText = "";
    [ObservableProperty] private string _spentText = "";
    [ObservableProperty] private string _savedText = "";
    [ObservableProperty] private string _netFormulaText = "";
    [ObservableProperty] private string _incomeHint = "";
    [ObservableProperty] private string _plannedHint = "";
    [ObservableProperty] private string _spentHint = "";
    [ObservableProperty] private string _savedHint = "";
    [ObservableProperty] private bool _hasRows;
    [ObservableProperty] private bool _hasStreams;
    [ObservableProperty] private bool _hasSavings;
    [ObservableProperty] private string _sharedText = "";

    [RelayCommand] private Task OpenPlanAsync() => nav.GoToAsync("plan");
    [RelayCommand] private Task OpenStatsAsync() => nav.GoToAsync("stats");

    /// <summary>Tapping a category: what happened to its expenses, who did it and when.</summary>
    [RelayCommand]
    private Task OpenCategoryHistoryAsync(CategoryRow row)
    {
        State.HistoryCategory = (row.CategoryId, row.Name);
        return nav.GoToAsync("category-history");
    }
    [RelayCommand] private Task OpenSavingsAsync() => nav.GoToAsync("//main/savings");

    /// <summary>
    /// "+": opens the Expenses tab with a new expense dated in the month on screen; from a category row's "+" it is
    /// already in that category, from the floating button the category is picked as usual.
    /// </summary>
    [RelayCommand]
    private Task AddExpenseAsync(CategoryRow? row)
    {
        if (!CanEdit) return Task.CompletedTask;
        (State.QuickAddExpense, State.QuickAddCategoryId) = (true, row?.CategoryId);
        return nav.GoToAsync("//main/expenses");
    }

    protected override async Task LoadAsync(CancellationToken ct)
    {
        var budget = State.Budget!;
        SharedText = budget.Role == BudgetRole.Owner ? "" : $"Shared by {budget.OwnerEmail} · {budget.Role}";

        var s = await budgets.GetSummaryAsync(BudgetId, State.Month, ct);
        var cur = budget.Currency;
        NetText = CurrencyText.Format(s.NetLeft, cur);
        var month = State.Month.ToString("MMMM", System.Globalization.CultureInfo.CurrentCulture);
        NetCaption = s.NetLeft < 0 ? $"More went out than came in, {month}" : $"Left to spend in {month}";
        NetFormulaText = $"{s.TotalIncome:N2} income − {s.TotalSpent:N2} spent − {s.TotalSaved:N2} saved";
        IncomeText = CurrencyText.Format(s.TotalIncome, cur);
        PlannedText = CurrencyText.Format(s.TotalPlanned, cur);
        SpentText = CurrencyText.Format(s.TotalSpent, cur);
        SavedText = CurrencyText.Format(s.TotalSaved, cur);

        var streams = s.IncomeStreams.Count(i => i.Currency == cur && i.Amount > 0);
        var planned = s.Categories.Count(c => c.Planned > 0);
        IncomeHint = streams switch { 0 => "Nothing received yet", 1 => "From 1 income stream", _ => $"From {streams} income streams" };
        PlannedHint = planned == 0 ? "No plan set yet" : $"Budget for {planned} {(planned == 1 ? "category" : "categories")}";
        SpentHint = s.TotalPlanned > 0 ? $"{s.TotalSpent / s.TotalPlanned * 100:0}% of the plan" : "Nothing planned to compare";
        SavedHint = s.TotalIncome > 0 ? $"{s.TotalSaved / s.TotalIncome * 100:0}% of income" : "Moved to savings pots";

        // Income or savings in other currencies: shown under the main figure as "Also left: 300.00 USD".
        var others = s.Totals.Where(t => t.Currency != cur).ToList();
        HasOtherCurrencies = others.Count > 0;
        OtherCurrenciesText = HasOtherCurrencies ? "Also left: " + string.Join(" · ", others.Select(t => CurrencyText.Format(t.Left, t.Currency))) : "";

        Rows.ReplaceWith(s.Categories.Select(c => new CategoryRow(c, cur)));
        Streams.ReplaceWith(s.IncomeStreams.Select(i => new AmountRow(i.Name, CurrencyText.Format(i.Amount, i.Currency))));
        Savings.ReplaceWith(s.Savings.Select(p => new AmountRow(p.Name, (p.Amount < 0 ? "" : "+") + CurrencyText.Format(p.Amount, p.Currency))));
        HasRows = Rows.Count > 0;
        HasStreams = Streams.Count > 0;
        HasSavings = Savings.Count > 0;
    }
}
