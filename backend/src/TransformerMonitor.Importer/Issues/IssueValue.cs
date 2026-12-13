using System.Globalization;
using System.Text.Json;

namespace TransformerMonitor.Importer.Issues;

// The Value recorded with a problem: what caused it, as raw JSON from the file, so the type and an empty or blank
// text show ("17" against 17, "" against "  "). Null means the file does not have the property.
public static class IssueValue
{
    // Any value can be long, e.g. an item that is not a JSON object is its own value, so every value is cut.
    public const int MaxLength = 200;

    public static string Of(JsonElement value) => Cut(value.GetRawText());

    // A property of an item or a reading; null if it does not have the property.
    public static string? Of(JsonElement element, string property) =>
        element.TryGetProperty(property, out var value) ? Of(value) : null;

    // Cuts after MaxLength characters, never inside a surrogate pair, and says how long the whole text was.
    public static string Cut(string text)
    {
        if (text.Length <= MaxLength)
            return text;
        var length = char.IsHighSurrogate(text[MaxLength - 1]) ? MaxLength - 1 : MaxLength;
        return string.Concat(text.AsSpan(0, length),
            string.Create(CultureInfo.InvariantCulture, $"…[cut: {text.Length} chars]"));
    }
}
