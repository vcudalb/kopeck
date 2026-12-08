using Kopeck.Domain.Common;

namespace Kopeck.Domain.History;

/// <summary>
/// One action on an entry: who added, changed or deleted it, when, and which values changed. Rows are only ever added,
/// never edited, and outlive the entry itself (a deleted expense keeps its history).
/// </summary>
public sealed class EntryChange : IBudgetOwned
{
    private EntryChange() { }   // EF Core

    public EntryChange(Guid budgetId, EntryKind kind, Guid entryId, Guid? parentId, Guid? previousParentId, EntryAction action, Actor by,
        DateTime utcNow, IReadOnlyList<FieldChange> changes)
    {
        BudgetId = budgetId;
        Kind = kind;
        EntryId = entryId;
        ParentId = parentId;
        PreviousParentId = previousParentId;
        Action = action;
        ByUserId = by.UserId;
        ByName = by.Name;
        At = utcNow;
        Changes = changes;
    }

    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid BudgetId { get; private set; }
    public EntryKind Kind { get; private set; }
    public Guid EntryId { get; private set; }

    /// <summary>The category, income stream or savings pot the entry belonged to after this action (before it, for a delete).</summary>
    public Guid? ParentId { get; private set; }

    /// <summary>Set only when this action moved the entry: where it was before. The move shows in both groups' history.</summary>
    public Guid? PreviousParentId { get; private set; }

    public EntryAction Action { get; private set; }
    public DateTime At { get; private set; }
    public Guid ByUserId { get; private set; }
    public string ByName { get; private set; } = "";
    public IReadOnlyList<FieldChange> Changes { get; private set; } = [];
}
