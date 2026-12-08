using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Kopeck.Contracts;
using Kopeck.Mobile.Services;
using Kopeck.Mobile.Views.Charts;
using Microsoft.Extensions.Logging;

namespace Kopeck.Mobile.ViewModels;

/// <summary>
/// Stats for one month or one year, stepped with the arrows.
/// Month: the spending split bar and a table of category, planned, current (spent so far) and % of plan used.
/// Year: totals, income vs spent per month (or one category's spent vs planned, picked from the filter or by tapping it
/// in the ranking), and every category's share of the year; tapping a month shows its numbers as text.
/// Amounts are in the budget currency only. The month is the app-wide one, so stepping it here moves the other screens too.
/// </summary>
public partial class StatsViewModel : BudgetViewModel
{
    private const string AllCategories = "All categories";

    private readonly IBudgetsApi _budgets;
    private YearSummaryDto? _year;
    private MonthSummaryDto? _month;
    private CategoryColors? _yearColors;
    private int _yearNumber;

    public StatsViewModel(IBudgetsApi budgets, AppState state, IDialogService dialogs, ILogger<StatsViewModel> logger)
        : base(state, dialogs, logger)
    {
        _budgets = budgets;
        _yearNumber = state.Month.Year;
        _isYearView = state.OpenStatsOnYear;
        state.OpenStatsOnYear = false;
    }

    // ---- view switch and period ----
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsMonthView))]
    private bool _isYearView;

    public bool IsMonthView => !IsYearView;

    [ObservableProperty] private string _periodText = "";

    [RelayCommand]
    private Task ShowMonthAsync() => SwitchViewAsync(year: false);

    [RelayCommand]
    private Task ShowYearAsync() => SwitchViewAsync(year: true);

    [RelayCommand] private Task PreviousPeriodAsync() => ShiftAsync(-1);
    [RelayCommand] private Task NextPeriodAsync() => ShiftAsync(1);

    // ---- month ----
    public ObservableCollection<StatsRow> MonthRows { get; } = [];
    [ObservableProperty] private IChart? _spendChart;
    [ObservableProperty] private bool _hasSpending;
    [ObservableProperty] private bool _hasMonthRows;
    [ObservableProperty] private StatsRow? _monthTotal;
    [ObservableProperty] private string _monthNote = "";

    // ---- year ----
    public ObservableCollection<LegendItem> Legend { get; } = [];
    public ObservableCollection<CategoryYearRow> Categories { get; } = [];
    public ObservableCollection<string> FilterOptions { get; } = [AllCategories];

    [ObservableProperty] private string _incomeText = "";
    [ObservableProperty] private string _spentText = "";
    [ObservableProperty] private string _savedText = "";
    [ObservableProperty] private string _leftText = "";
    [ObservableProperty] private string _currencyNote = "";
    [ObservableProperty] private string _chartTitle = "";
    [ObservableProperty] private IChart? _monthlyChart;
    [ObservableProperty] private int? _selectedMonth;
    [ObservableProperty] private string _selectedMonthText = "";
    [ObservableProperty] private bool _hasCategories;
    [ObservableProperty] private string _filter = AllCategories;

    partial void OnFilterChanged(string value) => BuildYearChart();
    partial void OnSelectedMonthChanged(int? value) => BuildYearChart();

    [RelayCommand]
    private void SelectMonth(int month) => SelectedMonth = SelectedMonth == month ? null : month;

    [RelayCommand]
    private void ShowCategory(CategoryYearRow row) => Filter = Filter == row.Name ? AllCategories : row.Name;

    protected override Task LoadAsync(CancellationToken ct) => IsYearView ? LoadYearAsync(ct) : LoadMonthAsync(ct);

    public override Task OnAppearingAsync()
    {
        ChartTheme.Subscribe(this, () => { BuildMonth(); BuildCategoryRows(); BuildYearChart(); });
        return base.OnAppearingAsync();
    }

    private Task SwitchViewAsync(bool year)
    {
        if (IsBusy || IsYearView == year) return Task.CompletedTask;
        IsYearView = year;
        if (year) _yearNumber = State.Month.Year; // the year of the month being looked at
        return RunAsync(LoadAsync);
    }

    private Task ShiftAsync(int step)
    {
        if (IsBusy) return Task.CompletedTask;
        if (IsYearView) _yearNumber += step;
        else State.Month = State.Month.AddMonths(step);
        return RunAsync(LoadAsync);
    }

    private async Task LoadMonthAsync(CancellationToken ct)
    {
        PeriodText = MonthText = State.MonthText;
        _month = await _budgets.GetSummaryAsync(BudgetId, State.Month, ct);
        BuildMonth();
    }

    /// <summary>The split bar plus the table: every category with a plan or spending, biggest spending first.</summary>
    private void BuildMonth()
    {
        if (_month is not { } s) return;
        var cur = s.Currency;
        var colors = new CategoryColors(s.Categories.Select(c => (c.CategoryId, c.Name)));

        // split bar: categories past the eighth share one neutral "other" segment (they are still named in the table)
        var spentRows = s.Categories.Where(c => c.Spent > 0).OrderByDescending(c => c.Spent).ToList();
        var segments = spentRows.Where(c => colors.HasOwnColor(c.CategoryId)).Select(c => new ShareSegment(c.Spent, colors.For(c.CategoryId))).ToList();
        var other = spentRows.Where(c => !colors.HasOwnColor(c.CategoryId)).Sum(c => c.Spent);
        if (other > 0) segments.Add(new ShareSegment(other, ChartPalette.Other));
        SpendChart = new ShareBarChart(segments);
        HasSpending = spentRows.Count > 0;

        MonthRows.ReplaceWith(s.Categories
            .Where(c => c.Status != CategoryStatus.Unused)
            .OrderByDescending(c => c.Spent).ThenByDescending(c => c.Planned)
            .Select(c => new StatsRow(c.Name, colors.For(c.CategoryId), Plain(c.Planned), Plain(c.Spent),
                c.Planned > 0 ? $"{c.PercentUsed:0}%" : "—", StatusPalette.For(c.Status))));
        HasMonthRows = MonthRows.Count > 0;

        var planned = s.Categories.Sum(c => c.Planned);
        var spent = s.Categories.Sum(c => c.Spent);
        MonthTotal = new StatsRow("Total", null, Plain(planned), Plain(spent),
            planned > 0 ? $"{spent / planned * 100:0}%" : "—", spent > planned ? StatusPalette.Over : StatusPalette.Good);
        MonthNote = $"Amounts in {cur}. % is how much of the plan is spent; — means no plan.";
    }

    private static string Plain(decimal amount) => amount.ToString("N2", CultureInfo.CurrentCulture);

    private async Task LoadYearAsync(CancellationToken ct)
    {
        PeriodText = _yearNumber.ToString(CultureInfo.InvariantCulture);
        var data = await _budgets.GetYearSummaryAsync(BudgetId, _yearNumber, ct);
        _year = data;
        _yearColors = new CategoryColors(data.Categories.Select(c => (c.CategoryId, c.Name)));

        var cur = data.Currency;
        var income = data.Months.Sum(m => m.Income);
        var spent = data.Months.Sum(m => m.Spent);
        var saved = data.Months.Sum(m => m.Saved);
        IncomeText = $"{income:N2}";
        SpentText = $"{spent:N2}";
        SavedText = $"{saved:N2}";
        LeftText = CurrencyText.Format(income - spent - saved, cur);
        CurrencyNote = $"All amounts in {cur}. Income and savings in other currencies are not included.";

        // keep the chosen category if it still exists this year
        var names = data.Categories.Select(c => c.Name).ToList();
        if (Filter != AllCategories && !names.Contains(Filter)) Filter = AllCategories;
        var keep = Filter;
        FilterOptions.ReplaceWith([AllCategories, .. names]);
        Filter = keep;

        BuildCategoryRows();

        // open on the month being looked at elsewhere in the app, when it is in this year
        SelectedMonth = State.Month.Year == _yearNumber ? State.Month.Month - 1 : null;
        BuildYearChart();
    }

    private void BuildCategoryRows()
    {
        if (_year is null || _yearColors is null) return;
        var spent = _year.Categories.Sum(c => c.Spent);
        var max = _year.Categories.Select(c => c.Spent).DefaultIfEmpty(0).Max();
        Categories.ReplaceWith(_year.Categories.Where(c => c.Spent > 0).OrderByDescending(c => c.Spent).Select(c =>
        {
            var color = _yearColors.For(c.CategoryId);
            return new CategoryYearRow(c.CategoryId, c.Name, color, CurrencyText.Format(c.Spent, _year.Currency),
                $"{c.Spent / spent * 100:0}%", new RowBarChart((double)(c.Spent / max), color));
        }));
        HasCategories = Categories.Count > 0;
    }

    private void BuildYearChart()
    {
        if (_year is null || _yearColors is null) return;
        var cur = _year.Currency;
        var category = _year.Categories.FirstOrDefault(c => c.Name == Filter);
        string MonthName(int m) => new DateTime(_yearNumber, m + 1, 1).ToString("MMMM", CultureInfo.CurrentCulture);

        if (category is null)
        {
            var income = new BarSeries("Income", _year.Months.Select(m => m.Income).ToList(), ChartPalette.Series1);
            var spent = new BarSeries("Spent", _year.Months.Select(m => m.Spent).ToList(), ChartPalette.Series2);
            ChartTitle = "Income vs spent";
            MonthlyChart = new MonthlyBarsChart([income, spent], null, SelectedMonth);
            Legend.ReplaceWith([new LegendItem(income.Name, income.Color, false), new LegendItem(spent.Name, spent.Color, false)]);
            SelectedMonthText = SelectedMonth is { } m
                ? $"{MonthName(m)}: income {CurrencyText.Format(_year.Months[m].Income, cur)} · spent {CurrencyText.Format(_year.Months[m].Spent, cur)} · saved {CurrencyText.Format(_year.Months[m].Saved, cur)}"
                : "Tap a month to see its numbers.";
        }
        else
        {
            var color = _yearColors.For(category.CategoryId);
            var spent = new BarSeries("Spent", category.MonthlySpent, color);
            ChartTitle = $"{category.Name}: spent vs planned";
            MonthlyChart = new MonthlyBarsChart([spent], category.MonthlyPlanned, SelectedMonth);
            Legend.ReplaceWith([new LegendItem("Spent", color, false), new LegendItem("Planned", ChartPalette.Marker, true)]);
            SelectedMonthText = SelectedMonth is { } m
                ? $"{MonthName(m)}: spent {CurrencyText.Format(category.MonthlySpent[m], cur)} of {CurrencyText.Format(category.MonthlyPlanned[m], cur)} planned"
                : "Tap a month to see its numbers.";
        }
    }
}
