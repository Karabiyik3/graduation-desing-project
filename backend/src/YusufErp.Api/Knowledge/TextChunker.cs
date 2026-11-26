using System.Text;
using System.Text.RegularExpressions;

namespace YusufErp.Api.Knowledge;

/// <summary>A passage ready to embed; Location is shown in citations ("Section 3").</summary>
public sealed record Chunk(int Ordinal, string Location, string Content);

/// <summary>
/// Heading-aware chunker for UTF-8 text documents. Numbered ("3. Approval") or markdown headings
/// start a new section; paragraphs are packed up to TargetChars and each passage carries its heading.
/// </summary>
public static partial class TextChunker
{
    public const int TargetChars = 1200;
    private const int MinCharsBeforeHeadingSplit = 250;

    public static readonly IReadOnlyDictionary<string, string> SupportedTypes =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { [".txt"] = "text/plain", [".md"] = "text/markdown" };

    [GeneratedRegex(@"^\s*(#{1,4}\s+.+|(\d+(\.\d+)*)\.?\s+[A-Z].{0,90})$")]
    private static partial Regex HeadingRegex();

    [GeneratedRegex(@"^\s*#*\s*(\d+(\.\d+)*)")]
    private static partial Regex SectionNumberRegex();

    /// <summary>Decodes strict UTF-8; returns null for binary or non-UTF-8 input.</summary>
    public static string? Decode(byte[] content)
    {
        try
        {
            var text = new UTF8Encoding(false, true).GetString(content).Replace("\r\n", "\n", StringComparison.Ordinal);
            return text.Contains('\0', StringComparison.Ordinal) || string.IsNullOrWhiteSpace(text) ? null : text;
        }
        catch (DecoderFallbackException)
        {
            return null;
        }
    }

    public static IReadOnlyList<Chunk> Split(string text)
    {
        var chunks = new List<Chunk>();
        var buffer = new StringBuilder();
        string? heading = null;

        void Flush()
        {
            var body = buffer.ToString().Trim();
            buffer.Clear();
            if (body.Length == 0) return;
            var content = heading is null || body.Contains(heading, StringComparison.Ordinal) ? body : heading + "\n" + body;
            chunks.Add(new Chunk(chunks.Count, Locate(heading), content));
        }

        foreach (var raw in text.Split("\n\n", StringSplitOptions.RemoveEmptyEntries))
        {
            var paragraph = raw.Trim();
            if (paragraph.Length == 0) continue;

            var firstLine = paragraph.Split('\n')[0];
            if (HeadingRegex().IsMatch(firstLine))
            {
                if (buffer.Length >= MinCharsBeforeHeadingSplit || heading is not null) Flush();
                heading = firstLine.Trim().TrimStart('#').Trim();
            }

            if (buffer.Length > 0 && buffer.Length + paragraph.Length > TargetChars) Flush();
            buffer.Append(paragraph).Append("\n\n");

            while (buffer.Length > TargetChars * 2)
            {
                var all = buffer.ToString();
                var cut = all.LastIndexOf(". ", TargetChars, StringComparison.Ordinal);
                if (cut <= 0) cut = TargetChars;
                buffer.Clear().Append(all.AsSpan(0, cut + 1));
                Flush();
                buffer.Append(all.AsSpan(cut + 1));
            }
        }
        Flush();
        return chunks;
    }

    private static string Locate(string? heading)
    {
        if (heading is null) return "Document";
        var match = SectionNumberRegex().Match(heading);
        var location = match.Success ? "Section " + match.Groups[1].Value : heading;
        return location.Length <= 200 ? location : location[..200];
    }
}
