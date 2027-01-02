using System.Text;
using System.Xml;

namespace Broiler.Cells.Core;

/// <summary>Text as cells and workbook files can hold it.</summary>
internal static class CellText
{
    /// <summary>
    /// Turns every kind of line break into the one that cells know. Word and PowerPoint, for example, copy a break within a
    /// paragraph as a vertical tab.
    /// </summary>
    public static string UnifyLineBreaks(string text) => text.AsSpan().IndexOfAny('\r', '\v', '\f') < 0
        ? text
        : text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n').Replace('\v', '\n').Replace('\f', '\n');

    /// <summary>
    /// Leaves out the characters that XLSX and ODS files cannot hold. They are invisible, and a single one would keep the
    /// whole workbook from being saved.
    /// </summary>
    public static string ForFile(string text)
    {
        text = UnifyLineBreaks(text);
        if (text.All(XmlConvert.IsXmlChar))
            return text;

        var kept = new StringBuilder(text.Length);
        for (int i = 0; i < text.Length; i++)
        {
            if (XmlConvert.IsXmlChar(text[i]))
                kept.Append(text[i]);
            else if (i + 1 < text.Length && XmlConvert.IsXmlSurrogatePair(text[i + 1], text[i]))
                kept.Append(text[i]).Append(text[++i]);
        }

        return kept.Length == text.Length ? text : kept.ToString();
    }
}
