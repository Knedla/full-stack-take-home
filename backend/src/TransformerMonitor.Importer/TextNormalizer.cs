using System.Text.RegularExpressions;

namespace TransformerMonitor.Importer;

// The one rule for every free text from a file: white space around it is removed, and each run of it inside
// (spaces, tabs, line breaks) becomes one space.
internal static partial class TextNormalizer
{
    public static string Normalize(string text) => WhiteSpace().Replace(text.Trim(), " ");

    [GeneratedRegex(@"\s+")]
    private static partial Regex WhiteSpace();
}
