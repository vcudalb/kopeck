using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Kopeck.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddHistoryParent : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "ParentId",
                table: "EntryChanges",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "PreviousParentId",
                table: "EntryChanges",
                type: "TEXT",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_EntryChanges_BudgetId_ParentId_At",
                table: "EntryChanges",
                columns: new[] { "BudgetId", "ParentId", "At" });

            migrationBuilder.CreateIndex(
                name: "IX_EntryChanges_BudgetId_PreviousParentId",
                table: "EntryChanges",
                columns: new[] { "BudgetId", "PreviousParentId" });

            // Fill in the group for history recorded so far. First from the recorded values, which also covers deleted
            // entries and moves (best effort: matched by name, so a group renamed since is not found), then from the
            // entry itself for steps that did not record the group's name.
            // Kind: 1 expense, 2 income, 3 savings entry. Action: 2 updated, 3 deleted.
            foreach (var (kind, field, groups, entries, fk) in new[]
            {
                (1, "Category", "Categories", "Expenses", "CategoryId"),
                (2, "Stream", "IncomeStreams", "Incomes", "StreamId"),
                (3, "Pot", "SavingsPots", "SavingsEntries", "PotId"),
            })
            {
                var byName = $"FROM {groups} g, json_each(EntryChanges.Changes) j WHERE g.BudgetId = EntryChanges.BudgetId "
                             + $"AND json_extract(j.value, '$.Field') = '{field}' AND g.Name = ";
                migrationBuilder.Sql($"UPDATE EntryChanges SET ParentId = (SELECT g.Id {byName}"
                                     + "CASE WHEN EntryChanges.Action = 3 THEN json_extract(j.value, '$.Old') ELSE json_extract(j.value, '$.New') END) "
                                     + $"WHERE Kind = {kind};");
                migrationBuilder.Sql($"UPDATE EntryChanges SET PreviousParentId = (SELECT g.Id {byName}json_extract(j.value, '$.Old')) "
                                     + $"WHERE Kind = {kind} AND Action = 2;");
                migrationBuilder.Sql($"UPDATE EntryChanges SET ParentId = (SELECT x.{fk} FROM {entries} x WHERE x.Id = EntryChanges.EntryId) "
                                     + $"WHERE Kind = {kind} AND ParentId IS NULL;");
            }
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_EntryChanges_BudgetId_ParentId_At",
                table: "EntryChanges");

            migrationBuilder.DropIndex(
                name: "IX_EntryChanges_BudgetId_PreviousParentId",
                table: "EntryChanges");

            migrationBuilder.DropColumn(
                name: "ParentId",
                table: "EntryChanges");

            migrationBuilder.DropColumn(
                name: "PreviousParentId",
                table: "EntryChanges");
        }
    }
}
