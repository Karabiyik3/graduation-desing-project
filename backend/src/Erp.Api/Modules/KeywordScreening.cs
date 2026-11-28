using System.Globalization;
using System.Text;
using Erp.Contracts.Erp;

namespace Erp.Api.Modules;

/// <summary>
/// Deterministic, explainable CV keyword screening. Text and terms are folded the same way (case, Turkish letters, accents)
/// one character at a time, so match positions map straight back to the original CV for snippets.
/// </summary>
public static class KeywordScreening
{
    public const string RuleVersion = "keywords-v1";

    public static string Fold(string value)
    {
        var chars = new char[value.Length];
        for (var i = 0; i < value.Length; i++) chars[i] = FoldChar(value[i]);
        return new string(chars);
    }

    private static char FoldChar(char c) => c switch
    {
        'İ' or 'I' or 'ı' => 'i',
        'Ş' or 'ş' => 's',
        'Ğ' or 'ğ' => 'g',
        'Ü' or 'ü' => 'u',
        'Ö' or 'ö' => 'o',
        'Ç' or 'ç' => 'c',
        _ => StripAccent(char.ToLowerInvariant(c)),
    };

    private static char StripAccent(char c)
    {
        if (c < 128) return c;
        var decomposed = c.ToString().Normalize(NormalizationForm.FormD);
        return decomposed.Length > 0 && CharUnicodeInfo.GetUnicodeCategory(decomposed[0]) != UnicodeCategory.NonSpacingMark ? decomposed[0] : c;
    }

    /// <summary>First whole-term position. A side is checked for a word boundary only when the term's edge is a letter or digit ("Java" ≠ "JavaScript", ".NET" in "ASP.NET").</summary>
    public static int Find(string foldedText, string term)
    {
        var folded = Fold(term.Trim());
        if (folded.Length == 0) return -1;
        var checkStart = char.IsLetterOrDigit(folded[0]);
        var checkEnd = char.IsLetterOrDigit(folded[^1]);
        for (var index = foldedText.IndexOf(folded, StringComparison.Ordinal); index >= 0; index = foldedText.IndexOf(folded, index + 1, StringComparison.Ordinal))
        {
            var end = index + folded.Length;
            var startOk = !checkStart || index == 0 || !char.IsLetterOrDigit(foldedText[index - 1]);
            var endOk = !checkEnd || end == foldedText.Length || !(char.IsLetterOrDigit(foldedText[end]) || foldedText[end] == '#' || foldedText[end] == '+');
            if (startOk && endOk) return index;
        }
        return -1;
    }

    public static ScreeningDto Screen(string cvText, bool readable, KeywordRule[] rules, decimal minScore, DateTimeOffset now)
    {
        if (!readable)
            return new(null, "Unscored", "ManualReview", [], rules.Select(r => r.Keyword).ToArray(), ["Unreadable"], RuleVersion, now);
        var folded = Fold(cvText);
        var matched = new List<KeywordMatch>();
        var missing = new List<string>();
        foreach (var rule in rules)
        {
            var hit = new[] { rule.Keyword }.Concat(rule.Synonyms).Select(term => (term, index: Find(folded, term))).FirstOrDefault(x => x.index >= 0);
            if (hit.term is null) { missing.Add(rule.Keyword); continue; }
            matched.Add(new(rule.Keyword, hit.term, rule.Weight, rule.Required, Snippet(cvText, hit.index, Fold(hit.term.Trim()).Length)));
        }
        var total = rules.Sum(r => r.Weight);
        var score = total == 0 ? 0 : decimal.Round(100m * matched.Sum(m => m.Weight) / total, 1);
        var flags = new List<string>();
        if (matched.Count == 0) flags.Add("NoKeywordMatch");
        if (rules.Any(r => r.Required && missing.Contains(r.Keyword))) flags.Add("MissingRequired");
        if (score < minScore) flags.Add("BelowThreshold");
        var band = score >= 75 ? "Strong" : score >= 50 ? "Medium" : "Weak";
        var recommendation = flags.Contains("NoKeywordMatch") || flags.Contains("MissingRequired") ? "EliminationCandidate" : "Review";
        return new(score, band, recommendation, matched.ToArray(), missing.ToArray(), flags.ToArray(), RuleVersion, now);
    }

    private static string Snippet(string text, int index, int length)
    {
        var start = Math.Max(0, index - 60);
        var end = Math.Min(text.Length, index + length + 60);
        var snippet = text[start..end].Replace('\n', ' ').Trim();
        return (start > 0 ? "…" : "") + snippet + (end < text.Length ? "…" : "");
    }
}
