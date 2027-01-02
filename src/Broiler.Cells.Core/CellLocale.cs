using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Broiler.Documents.Model;

namespace Broiler.Cells.Core;

/// <summary>
/// Translates between the invariant text a workbook stores (<c>1234.5</c>, <c>2026-12-31</c>) and the
/// text a person reads and types in the workbook's locale (<c>1234,5</c>, <c>31.12.2026</c>).
/// </summary>
public static class CellLocale
{
    private const string IsoDate = "yyyy-MM-dd";
    private const string IsoDateTime = "yyyy-MM-ddTHH:mm:ss";
    private static readonly string[] IsoPatterns = [IsoDate, IsoDateTime];

    /// <summary>
    /// Turns typed text into the invariant text and entry mode that store it. Formulas and explicit text
    /// are not translated: a formula reads the same in every locale.
    /// </summary>
    /// <exception cref="FormatException">The mode asks for a number or date and the locale reads none.</exception>
    public static (string Text, CellEntryMode Mode) ToInvariantInput(string input, CellEntryMode mode, CultureInfo culture)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(culture);
        if (IsInvariant(culture) || input.Length == 0
            || mode is not (CellEntryMode.Auto or CellEntryMode.Number or CellEntryMode.Date)
            || (mode == CellEntryMode.Auto && input[0] is '=' or '\''))
            return (input, mode);

        if (mode != CellEntryMode.Number)
        {
            if (TryReadIsoDate(input, out _)) return (input, mode);
            if (TryReadDate(input, culture, out DateTime date))
                return (date.ToString(date.TimeOfDay == TimeSpan.Zero ? IsoDate : IsoDateTime, CultureInfo.InvariantCulture), mode);
            if (mode == CellEntryMode.Date)
                throw new FormatException($"Invalid Date value. Enter a date like {FormatDate(new DateTime(2026, 12, 31), culture)} or 2026-12-31.");
        }

        // "007" is an identifier in every locale, and the invariant parser keeps it as text.
        if (mode == CellEntryMode.Auto && HasLeadingZero(input)) return (input, mode);
        if (TryReadNumber(input, culture, out string number)) return (number, mode);
        if (mode == CellEntryMode.Number)
            throw new FormatException($"Invalid Number value. Enter a number like {1234.5.ToString("0.0", culture)}.");

        // "1.5" is no number in a German workbook, so the invariant parser must not make it one.
        return IsInvariantNumber(input) ? (input, CellEntryMode.Text) : (input, mode);
    }

    /// <summary>Turns a typed rule operand into the invariant text rules are stored in.</summary>
    public static string ToInvariantText(string input, CultureInfo culture) =>
        ToInvariantInput(input, CellEntryMode.Auto, culture).Text;

    /// <summary>Shows stored invariant text, when it is a number or date, as the locale writes it.</summary>
    public static string ToLocalText(string text, CultureInfo culture)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(culture);
        if (IsInvariant(culture)) return text;
        if (TryReadIsoDate(text, out DateTime date)) return FormatDate(date, culture);
        return !HasLeadingZero(text) && IsInvariantNumber(text) ? LocalizePoint(text, culture) : text;
    }

    /// <summary>The text to edit for a cell: its raw value in the locale, or its formula.</summary>
    internal static string EditText(CellContent content, CultureInfo culture) =>
        content.Formula is null && content.Value.IsNumber ? ToLocalText(content.Input, culture) : content.Input;

    internal static string FormatNumber(CellValue value, string? format, CultureInfo culture)
    {
        // The formatter ignores the culture for General.
        if (string.IsNullOrWhiteSpace(format) || string.Equals(format.Trim(), "General", StringComparison.OrdinalIgnoreCase))
            return LocalizePoint(CellNumberFormatter.Format(value, format, CultureInfo.InvariantCulture).Text, culture);
        return CellNumberFormatter.Format(value, format, culture).Text;
    }

    internal static bool IsInvariant(CultureInfo culture) => culture.Name.Length == 0;

    internal static bool TryReadIsoDate(string text, out DateTime date) =>
        DateTime.TryParseExact(text, IsoPatterns, CultureInfo.InvariantCulture, DateTimeStyles.None, out date);

    private static bool HasLeadingZero(string text) => text.Length > 1 && text[0] == '0' && char.IsDigit(text[1]);

    private static bool IsInvariantNumber(string text) =>
        double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double number) && double.IsFinite(number);

    private static string LocalizePoint(string text, CultureInfo culture) =>
        text.Replace(".", culture.NumberFormat.NumberDecimalSeparator, StringComparison.Ordinal);

    /// <summary>
    /// Reads a number whose group separators stand where the locale puts them; .NET itself ignores
    /// where they stand and reads a German "1.5" as 15. Keeps the digits as typed.
    /// </summary>
    private static bool TryReadNumber(string input, CultureInfo culture, out string number)
    {
        number = string.Empty;
        string decimalSeparator = Unify(culture.NumberFormat.NumberDecimalSeparator);
        string point = Regex.Escape(decimalSeparator);
        string group = Unify(culture.NumberFormat.NumberGroupSeparator);
        if (group == decimalSeparator) group = string.Empty; // mn-Mong-MN names a comma for both.
        string separator = group.Length == 0 ? "(?!)" : Regex.Escape(group);
        Match match = Regex.Match(Unify(input),
            $@"^\s*(?<sign>[+-]?)(?<whole>[0-9]+(?:{separator}[0-9]+)*)?(?:{point}(?<fraction>[0-9]*))?(?<exponent>[eE][+-]?[0-9]+)?\s*$",
            RegexOptions.CultureInvariant);
        string whole = match.Groups["whole"].Value;
        string fraction = match.Groups["fraction"].Value;
        if (!match.Success || whole.Length + fraction.Length == 0) return false;

        if (group.Length > 0 && whole.Contains(group, StringComparison.Ordinal))
        {
            string digits = whole.Replace(group, string.Empty, StringComparison.Ordinal);
            if (Group(digits, group, culture.NumberFormat.NumberGroupSizes) != whole) return false;
            whole = digits;
        }

        number = match.Groups["sign"].Value + (whole.Length == 0 ? "0" : whole)
            + (fraction.Length == 0 ? string.Empty : "." + fraction) + match.Groups["exponent"].Value;
        return IsInvariantNumber(number);
    }

    private static string Group(string digits, string separator, int[] sizes)
    {
        var result = new StringBuilder(digits);
        int position = digits.Length;
        for (int i = 0; sizes.Length > 0; i++)
        {
            int size = sizes[Math.Min(i, sizes.Length - 1)];
            position -= size;
            if (size == 0 || position <= 0) break;
            result.Insert(position, separator);
        }
        return result.ToString();
    }

    /// <summary>Accepts the space, apostrophe and minus on a keyboard for the typographic ones cultures name.</summary>
    private static string Unify(string text) => text
        .Replace('\u00A0', ' ').Replace('\u202F', ' ').Replace('\u2009', ' ')
        .Replace('\u2019', '\'').Replace('\u2212', '-');

    private static bool TryReadDate(string input, CultureInfo culture, out DateTime date)
    {
        date = default;
        if (culture.DateTimeFormat.Calendar is not GregorianCalendar) return false;
        string day = Regex.Replace(DatePattern(culture), "d{1,2}", "d");
        day = Regex.Replace(day, "M{1,2}", "M");
        string[] patterns = [.. new[] { day, day.Replace("yyyy", "yy", StringComparison.Ordinal) }
            .SelectMany(p => new[] { p, p + " H:mm", p + " H:mm:ss" })];
        return DateTime.TryParseExact(input, patterns, culture, DateTimeStyles.AllowWhiteSpaces, out date);
    }

    private static string FormatDate(DateTime date, CultureInfo culture)
    {
        bool hasTime = date.TimeOfDay != TimeSpan.Zero;
        // Another calendar's year would read as a wrong date when typed back.
        if (culture.DateTimeFormat.Calendar is not GregorianCalendar)
            return date.ToString(hasTime ? IsoDateTime : IsoDate, CultureInfo.InvariantCulture);
        return date.ToString(DatePattern(culture) + (hasTime ? " HH':'mm':'ss" : string.Empty), culture);
    }

    /// <summary>The culture's numeric short date with a four-digit year, without literal words.</summary>
    private static string DatePattern(CultureInfo culture)
    {
        string pattern = Regex.Replace(culture.DateTimeFormat.ShortDatePattern, "'[^']*'", string.Empty).Trim();
        pattern = Regex.Replace(pattern, "y+", "yyyy");
        return pattern.Contains("MMM", StringComparison.Ordinal) || !pattern.Contains('d') || !pattern.Contains('M') || !pattern.Contains('y')
            ? IsoDate : pattern;
    }
}
