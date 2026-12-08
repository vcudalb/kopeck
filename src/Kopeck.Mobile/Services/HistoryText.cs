using System.Globalization;

namespace Kopeck.Mobile.Services;

/// <summary>History values are stored as plain text (yyyy-MM-dd, 20.00); this shows them the way the rest of the app does.</summary>
public static class HistoryText
{
    public static string Show(string field, string? value, string currency)
    {
        if (string.IsNullOrEmpty(value)) return "—";
        if (field == "Date" && DateOnly.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d))
            return d.ToString("d MMM yyyy", CultureInfo.CurrentCulture);
        if (field == "Amount" && decimal.TryParse(value, NumberStyles.Number, CultureInfo.InvariantCulture, out var amount))
            return CurrencyText.Format(amount, currency);
        return value;
    }

    /// <summary>"Amount: 45.00 EUR → 52.50 EUR", one line per changed value.</summary>
    public static IEnumerable<string> ChangeLines(IEnumerable<Kopeck.Contracts.FieldChangeDto> changes, string currency) =>
        changes.Select(c => $"{c.Field}: {Show(c.Field, c.Old, currency)} → {Show(c.Field, c.New, currency)}");
}
