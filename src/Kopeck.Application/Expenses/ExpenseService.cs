using Kopeck.Application.Abstractions;
using Kopeck.Application.Common;
using Kopeck.Application.History;
using Kopeck.Contracts;
using Kopeck.Domain.Categories;
using Kopeck.Domain.Common;
using Kopeck.Domain.Expenses;
using Kopeck.Domain.History;
using Microsoft.EntityFrameworkCore;

namespace Kopeck.Application.Expenses;

/// <summary>
/// Every expense belongs to a category of the same budget. Adding, changing and deleting are stamped (who, when) and
/// recorded in the expense's history with the values involved.
/// </summary>
public sealed class ExpenseService(IKopeckDbContext db, EntryAudit audit) : IExpenseService
{
    private static readonly Error UnknownCategory = Error.Validation("Unknown category.");

    public async Task<IReadOnlyList<ExpenseDto>> ListAsync(Guid budgetId, DateOnly month, Guid? categoryId, CancellationToken ct)
    {
        var (start, end) = month.MonthRange();
        var query = db.Expenses.AsNoTracking().InBudget(budgetId).Where(e => e.Date >= start && e.Date < end);
        if (categoryId is { } c) query = query.Where(e => e.CategoryId == c);

        // newest day first; on the same day, the most recently added first
        var expenses = await query.Include(e => e.Category).OrderByDescending(e => e.Date).ThenByDescending(e => e.CreatedAt).ToListAsync(ct);
        return expenses.Select(e => e.ToDto(e.Category!.Name)).ToList();
    }

    public async Task<Result<ExpenseDto>> CreateAsync(Guid budgetId, ExpenseRequest request, CancellationToken ct)
    {
        var category = await FindCategoryAsync(budgetId, request.CategoryId, ct);
        if (category is null) return UnknownCategory;

        var expense = new Expense(budgetId, category.Id, request.Date, request.Amount, request.Note);
        db.Expenses.Add(expense);
        audit.Created(expense, budgetId, EntryKind.Expense, expense.Id, category.Id, Values(expense, category.Name));
        await db.SaveChangesAsync(ct);
        return expense.ToDto(category.Name);
    }

    public async Task<Result<ExpenseDto>> UpdateAsync(Guid budgetId, Guid expenseId, ExpenseRequest request, CancellationToken ct)
    {
        var expense = await db.Expenses.InBudget(budgetId).Include(e => e.Category).FirstOrDefaultAsync(e => e.Id == expenseId, ct);
        if (expense is null) return Error.NotFound;
        var category = await FindCategoryAsync(budgetId, request.CategoryId, ct);
        if (category is null) return UnknownCategory;

        var (before, categoryBefore) = (Values(expense, expense.Category!.Name), expense.CategoryId);
        expense.Update(category.Id, request.Date, request.Amount, request.Note);
        if (audit.Updated(expense, budgetId, EntryKind.Expense, expense.Id, categoryBefore, category.Id, before, Values(expense, category.Name)))
            await db.SaveChangesAsync(ct);
        return expense.ToDto(category.Name);
    }

    public async Task<Result> DeleteAsync(Guid budgetId, Guid expenseId, CancellationToken ct)
    {
        var expense = await db.Expenses.InBudget(budgetId).Include(e => e.Category).FirstOrDefaultAsync(e => e.Id == expenseId, ct);
        if (expense is null) return Error.NotFound;

        audit.Deleted(budgetId, EntryKind.Expense, expense.Id, expense.CategoryId, Values(expense, expense.Category!.Name));
        db.Expenses.Remove(expense);
        await db.SaveChangesAsync(ct);
        return Result.Success;
    }

    /// <summary>
    /// What happened to an expense, newest first. Expenses added before history was kept show a single "added" step
    /// with who and when, but no values.
    /// </summary>
    public async Task<Result<IReadOnlyList<EntryChangeDto>>> HistoryAsync(Guid budgetId, Guid expenseId, CancellationToken ct)
    {
        var expense = await db.Expenses.AsNoTracking().InBudget(budgetId).FirstOrDefaultAsync(e => e.Id == expenseId, ct);
        var changes = await db.EntryChanges.AsNoTracking().InBudget(budgetId)
            .Where(c => c.Kind == EntryKind.Expense && c.EntryId == expenseId)
            .OrderByDescending(c => c.At).ToListAsync(ct);
        if (expense is null && changes.Count == 0) return Error.NotFound;

        var history = changes.Select(c => c.ToDto()).ToList();
        if (expense is not null && changes.All(c => c.Action != Domain.History.EntryAction.Created))
            history.Add(new EntryChangeDto(Contracts.EntryAction.Created, Mappings.Utc(expense.CreatedAt), expense.CreatedByName ?? "Someone", []));
        return history;
    }

    /// <summary>
    /// Everything that happened to the expenses of one category, newest first (at most <see cref="CategoryHistoryLimit"/>
    /// steps): adds, edits (including moves in or out of the category) and deletes, each with the expense it concerns.
    /// Expenses added before history was kept show as an "added" step with their current values.
    /// </summary>
    public async Task<Result<IReadOnlyList<CategoryChangeDto>>> CategoryHistoryAsync(Guid budgetId, Guid categoryId, CancellationToken ct)
    {
        if (!await db.Categories.InBudget(budgetId).AnyAsync(c => c.Id == categoryId, ct)) return Error.NotFound;

        var changes = await db.EntryChanges.AsNoTracking().InBudget(budgetId)
            .Where(c => c.Kind == EntryKind.Expense && (c.ParentId == categoryId || c.PreviousParentId == categoryId))
            .OrderByDescending(c => c.At).Take(CategoryHistoryLimit).ToListAsync(ct);

        // the expenses involved, as they are now (a deleted one is described by its last recorded values instead)
        var inCategory = await db.Expenses.AsNoTracking().InBudget(budgetId).Where(e => e.CategoryId == categoryId).ToListAsync(ct);
        var ids = changes.Select(c => c.EntryId).Concat(inCategory.Select(e => e.Id)).Distinct().ToList();
        var current = await db.Expenses.AsNoTracking().InBudget(budgetId).Where(e => ids.Contains(e.Id)).ToDictionaryAsync(e => e.Id, ct);
        var withCreated = await db.EntryChanges.AsNoTracking().InBudget(budgetId)
            .Where(c => c.Kind == EntryKind.Expense && c.Action == Domain.History.EntryAction.Created && ids.Contains(c.EntryId))
            .Select(c => c.EntryId).ToListAsync(ct);

        var history = changes.Select(c => current.TryGetValue(c.EntryId, out var e)
            ? c.ToCategoryChangeDto(e.Date, e.Amount, e.Note)
            : c.ToCategoryChangeDto(LastDate(c), LastAmount(c), c.Changes.FirstOrDefault(f => f.Field == "Note")?.Old)).ToList();

        // added before history was kept: no "Created" row, so show one from the expense's own stamp and values
        history.AddRange(inCategory.Where(e => !withCreated.Contains(e.Id)).Select(e => new CategoryChangeDto(
            e.Id, Contracts.EntryAction.Created, Mappings.Utc(e.CreatedAt), e.CreatedByName ?? "Someone",
            changes.Any(c => c.EntryId == e.Id) ? [] : Values(e, null).Where(v => v.Item2 is not null).Select(v => new FieldChangeDto(v.Item1, null, v.Item2)).ToList(),
            e.Date, e.Amount, e.Note)));

        return history.OrderByDescending(h => h.At).Take(CategoryHistoryLimit).ToList();

        static DateOnly? LastDate(Domain.History.EntryChange c) =>
            DateOnly.TryParseExact(c.Changes.FirstOrDefault(f => f.Field == "Date") is { } f ? f.Old ?? f.New : null, "yyyy-MM-dd",
                System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var d) ? d : null;
        static decimal? LastAmount(Domain.History.EntryChange c) =>
            decimal.TryParse(c.Changes.FirstOrDefault(f => f.Field == "Amount") is { } f ? f.Old ?? f.New : null,
                System.Globalization.NumberStyles.Number, System.Globalization.CultureInfo.InvariantCulture, out var a) ? a : null;
    }

    public const int CategoryHistoryLimit = 200;

    private static IReadOnlyList<(string, string?)> Values(Expense e, string? categoryName) =>
        [("Category", categoryName), ("Date", EntryAudit.Date(e.Date)), ("Amount", EntryAudit.Amount(e.Amount)), ("Note", e.Note)];

    private Task<Category?> FindCategoryAsync(Guid budgetId, Guid categoryId, CancellationToken ct) =>
        db.Categories.AsNoTracking().InBudget(budgetId).FirstOrDefaultAsync(c => c.Id == categoryId, ct);
}
