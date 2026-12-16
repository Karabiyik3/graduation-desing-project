namespace Erp.Contracts.Erp;

// B20c: AI layer for recruitment. It never changes the rule-based score and never decides; HR does.

public sealed record AiMatchDto(Guid ApplicationId, string CandidateName, decimal? RuleScore, decimal? Similarity, string? ModelId, long? PostingVersion, DateTimeOffset? ComputedAt);

public sealed record KeywordSuggestion(string Keyword, string[] Synonyms, int Weight, bool Required, string Reason);

public sealed record KeywordSuggestionsDto(KeywordSuggestion[] Suggestions, string[] Dropped, string ModelId);

public sealed record CvSentence(string Label, string Text);

public sealed record CandidateSummaryInput(string? Language);

public sealed record CandidateSummaryDto(Guid ApplicationId, string Text, bool Grounded, CvSentence[] CitedSentences, string ModelId, DateTimeOffset GeneratedAtUtc);
