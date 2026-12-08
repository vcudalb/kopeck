namespace Kopeck.Contracts;

/// <summary>
/// One action in a category's history: an expense added, changed, moved in or out, or deleted, with who, when (UTC) and
/// the values involved. Date, Amount and Note describe the expense as it is now, or as it was when it was deleted.
/// </summary>
public record CategoryChangeDto(Guid ExpenseId, EntryAction Action, DateTime At, string By, IReadOnlyList<FieldChangeDto> Changes,
    DateOnly? Date, decimal? Amount, string? Note);
