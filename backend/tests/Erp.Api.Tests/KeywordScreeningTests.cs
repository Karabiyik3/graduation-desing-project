using Xunit;
using Erp.Api.Modules;
using Erp.Contracts.Erp;

namespace Erp.Api.Tests;

public sealed class KeywordScreeningTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 27, 9, 0, 0, TimeSpan.Zero);
    private static readonly KeywordRule[] Rules = [new("C#", ["csharp"], 5, true), new("PostgreSQL", ["Postgres"], 3, false), new("Docker", [], 2, false)];

    [Fact]
    public void Folding_handles_turkish_letters_case_and_accents_one_to_one()
    {
        Assert.Equal("isguoc ii cafe", KeywordScreening.Fold("İŞĞÜÖÇ ıI café"));
        Assert.Equal("İŞĞÜÖÇ ıI café".Length, KeywordScreening.Fold("İŞĞÜÖÇ ıI café").Length);
    }

    [Theory]
    [InlineData("JavaScript developer", "Java", false)]
    [InlineData("Java, Spring Boot", "Java", true)]
    [InlineData("ASP.NET Core services", ".NET", true)]
    [InlineData("Worked with C# and C++", "C", false)]
    [InlineData("Worked with C# and C++", "C#", true)]
    [InlineData("YAZILIM GELİŞTİRME deneyimi", "yazılım geliştirme", true)]
    [InlineData("PostgreSQLAdmin", "PostgreSQL", false)]
    public void Whole_terms_match_only_on_word_boundaries(string text, string term, bool expected) =>
        Assert.Equal(expected, KeywordScreening.Find(KeywordScreening.Fold(text), term) >= 0);

    [Fact]
    public void Weighted_score_band_and_snippet_come_from_matched_keywords()
    {
        var result = KeywordScreening.Screen("Synthetic CV. Five years of CSharp services in Docker containers.", true, Rules, 50, Now);
        Assert.Equal((70.0m, "Medium", "Review"), (result.Score!.Value, result.Band, result.Recommendation));
        Assert.Equal(["PostgreSQL"], result.Missing);
        var csharp = Assert.Single(result.Matched, m => m.Keyword == "C#");
        Assert.Equal("csharp", csharp.Term);
        Assert.Contains("CSharp services", csharp.Snippet);
        Assert.Empty(result.Flags);
    }

    [Fact]
    public void No_match_or_missing_required_keyword_marks_an_elimination_candidate_only()
    {
        var none = KeywordScreening.Screen("Synthetic CV about gardening and cooking.", true, Rules, 50, Now);
        Assert.Equal((0m, "Weak", "EliminationCandidate"), (none.Score!.Value, none.Band, none.Recommendation));
        Assert.Contains("NoKeywordMatch", none.Flags);
        var noRequired = KeywordScreening.Screen("Synthetic CV with Postgres and Docker.", true, Rules, 40, Now);
        Assert.Equal((50m, "EliminationCandidate"), (noRequired.Score!.Value, noRequired.Recommendation));
        Assert.Equal(["MissingRequired"], noRequired.Flags);
        var strong = KeywordScreening.Screen("C#, PostgreSQL and Docker.", true, Rules, 50, Now);
        Assert.Equal((100m, "Strong", "Review"), (strong.Score!.Value, strong.Band, strong.Recommendation));
    }

    [Fact]
    public void Unreadable_cv_is_left_for_manual_review_without_a_score()
    {
        var result = KeywordScreening.Screen("", false, Rules, 50, Now);
        Assert.Equal((null, "Unscored", "ManualReview"), (result.Score, result.Band, result.Recommendation));
    }
}
