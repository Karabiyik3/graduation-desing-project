using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;
using Microsoft.EntityFrameworkCore;
using UglyToad.PdfPig;
using Erp.Api.Domain;
using Erp.Api.Persistence;
using Erp.Contracts.Erp;

namespace Erp.Api.Modules;

/// <summary>Plain text from an uploaded CV. Files that cannot be parsed are reported, never guessed.</summary>
public sealed class CvTextExtractor
{
    public const int MaxBytes = 2 * 1024 * 1024, MaxChars = 100_000;
    public static readonly string[] Extensions = [".pdf", ".docx", ".txt"];

    public (string Text, bool Readable) Extract(string fileName, byte[] content)
    {
        string text;
        try
        {
            text = Path.GetExtension(fileName).ToLowerInvariant() switch
            {
                ".pdf" => Pdf(content),
                ".docx" => Docx(content),
                _ => new UTF8Encoding(false, true).GetString(content),
            };
        }
        // Damaged, encrypted or mislabelled files: the application is kept and flagged for manual review.
        catch (Exception error) when (error is not OutOfMemoryException) { return ("", false); }
        text = string.Join('\n', text.Replace("\r", "").Split('\n').Select(x => x.Trim()).Where(x => x.Length > 0));
        if (text.Length > MaxChars) text = text[..MaxChars];
        return text.Count(char.IsLetter) < 20 ? ("", false) : (text, true);
    }

    private static string Pdf(byte[] content)
    {
        using var document = PdfDocument.Open(content);
        return string.Join('\n', document.GetPages().Select(page => string.Join(' ', page.GetWords().Select(word => word.Text))));
    }

    private static string Docx(byte[] content)
    {
        using var stream = new MemoryStream(content, writable: false);
        using var document = WordprocessingDocument.Open(stream, false);
        var body = document.MainDocumentPart?.Document?.Body;
        return body is null ? "" : string.Join('\n', body.Descendants<Paragraph>().Select(p => p.InnerText));
    }
}

public sealed class RecruitmentService(ErpDbContext db, CvTextExtractor extractor, TimeProvider time, Notifier notifier, GoogleClient google)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public async Task<JobPostingDto> SavePostingAsync(JobPostingInput input, CancellationToken ct)
    {
        Rules.Require(input.Status is "Draft" or "Open" or "Closed", "invalid_posting_status", "Choose Draft, Open or Closed.");
        Rules.Require(input.MinScore is >= 0 and <= 100, "invalid_min_score", "The minimum score must be 0 to 100.");
        Rules.Require(input.Keywords is { Length: > 0 and <= 50 }, "invalid_keywords", "Between 1 and 50 keywords are required.");
        Rules.Require(input.Description is not null && input.Description.Length <= 20000, "invalid_description", "The description can have at most 20000 characters.");
        var keywords = input.Keywords.Select(k =>
        {
            Rules.Require(k.Weight is >= 1 and <= 5, "invalid_keyword_weight", "Keyword weight must be 1 to 5.");
            var synonyms = (k.Synonyms ?? []).Select(x => x?.Trim() ?? "").Where(x => x.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            Rules.Require(synonyms.Length <= 10 && synonyms.All(x => x.Length <= 60), "invalid_synonyms", "Use at most 10 synonyms of up to 60 characters.");
            return new KeywordRule(Rules.Text(k.Keyword, 60), synonyms, k.Weight, k.Required);
        }).ToArray();
        Rules.Distinct(keywords.Select(x => x.Keyword.ToLowerInvariant()));
        if (input.Id is not null) await db.LockAsync<JobPosting>([input.Id.Value], ct);
        var posting = input.Id is null ? new JobPosting() : Rules.Found(await db.Set<JobPosting>().FindAsync([input.Id.Value], ct));
        if (input.Id is not null) Rules.Version(posting.Version, input.ExpectedVersion);
        var rulesChanged = input.Id is null || posting.MinScore != input.MinScore || posting.Keywords != JsonSerializer.Serialize(keywords, Json);
        posting.Title = Rules.Text(input.Title, 120); posting.Description = input.Description!.Trim(); posting.Status = input.Status;
        posting.MinScore = input.MinScore; posting.Keywords = JsonSerializer.Serialize(keywords, Json);
        if (input.Id is null) db.Add(posting);
        await db.SaveChangesAsync(ct);
        // New rules apply to every CV of the posting in the same transaction; earlier results stay as history.
        if (rulesChanged && input.Id is not null)
        {
            foreach (var application in await db.Set<JobApplication>().Where(x => x.PostingId == posting.Id).OrderBy(x => x.Id).ToArrayAsync(ct))
                Screen(application, posting);
            await db.SaveChangesAsync(ct);
        }
        return Dto(posting, await db.Set<JobApplication>().CountAsync(x => x.PostingId == posting.Id, ct));
    }

    public async Task<ApplicationDto> AddApplicationAsync(Guid postingId, ApplicationInput input, CancellationToken ct)
    {
        await db.LockAsync<JobPosting>([postingId], ct);
        var posting = Rules.Found(await db.Set<JobPosting>().FindAsync([postingId], ct));
        Rules.Require(posting.Status == "Open", "posting_not_open", "Applications can only be added to an open posting.", 409);
        var fileName = Rules.Text(Path.GetFileName(input.FileName ?? ""), 160);
        var extension = Path.GetExtension(fileName).ToLowerInvariant();
        Rules.Require(CvTextExtractor.Extensions.Contains(extension), "invalid_cv_type", "Upload a PDF, DOCX or TXT file.");
        byte[] content;
        try { content = Convert.FromBase64String(input.ContentBase64 ?? ""); }
        catch (FormatException) { throw new DomainException(422, "invalid_cv_content", "The file content is not valid base64."); }
        Rules.Require(content.Length is > 0 and <= CvTextExtractor.MaxBytes, "invalid_cv_size", "The CV must be between 1 byte and 2 MB.");
        var hash = Convert.ToHexString(SHA256.HashData(content));
        Rules.Require(!await db.Set<JobApplication>().AnyAsync(x => x.PostingId == postingId && x.FileHash == hash, ct), "duplicate_application", "This CV was already uploaded to the posting.", 409);
        var email = Rules.OptionalText(input.Email, 160);
        Rules.Require(email is null || System.Net.Mail.MailAddress.TryCreate(email, out _), "invalid_email", "Enter a valid e-mail address or leave it empty.");
        var (text, readable) = extractor.Extract(fileName, content);
        var application = new JobApplication
        {
            PostingId = postingId, CandidateName = Rules.Text(input.CandidateName, 160), Email = email, FileName = fileName,
            ContentType = extension switch { ".pdf" => "application/pdf", ".docx" => "application/vnd.openxmlformats-officedocument.wordprocessingml.document", _ => "text/plain" },
            FileSize = content.Length, FileHash = hash, CvText = text, ExtractionStatus = readable ? "Extracted" : "Unreadable", Status = "New",
        };
        db.Add(application);
        db.Add(new ApplicationFile { ApplicationId = application.Id, Content = content });
        Screen(application, posting);
        await db.SaveChangesAsync(ct);
        return Dto(application);
    }

    /// <summary>Scores one application and records an immutable result. Only a new application moves to Screened; decisions are never changed.</summary>
    private void Screen(JobApplication application, JobPosting posting)
    {
        var result = KeywordScreening.Screen(application.CvText, application.ExtractionStatus == "Extracted", Keywords(posting), posting.MinScore, time.GetUtcNow());
        application.Score = result.Score; application.Band = result.Band; application.Recommendation = result.Recommendation;
        if (application.Status == "New") application.Status = "Screened";
        db.Add(new ScreeningResult { ApplicationId = application.Id, PostingVersion = posting.Version, RuleVersion = result.RuleVersion, Score = result.Score, Band = result.Band,
            Recommendation = result.Recommendation, ComputedAt = result.ComputedAt, Details = JsonSerializer.Serialize(new { result.Matched, result.Missing, result.Flags }, Json) });
    }

    public async Task<ScreeningDto?> LatestScreeningAsync(Guid applicationId, CancellationToken ct)
    {
        var row = await db.Set<ScreeningResult>().AsNoTracking().Where(x => x.ApplicationId == applicationId).OrderByDescending(x => x.ComputedAt).ThenByDescending(x => x.CreatedAt).FirstOrDefaultAsync(ct);
        if (row is null) return null;
        var details = JsonSerializer.Deserialize<ScreeningDetails>(row.Details, Json)!;
        return new(row.Score, row.Band, row.Recommendation, details.Matched, details.Missing, details.Flags, row.RuleVersion, row.ComputedAt);
    }
    private sealed record ScreeningDetails(KeywordMatch[] Matched, string[] Missing, string[] Flags);

    /// <summary>Re-runs the current rules for every CV of a posting, e.g. for CVs uploaded before screening existed.</summary>
    public async Task<JobPostingDto> RescreenAsync(Guid postingId, VersionInput input, CancellationToken ct)
    {
        await db.LockAsync<JobPosting>([postingId], ct);
        var posting = Rules.Found(await db.Set<JobPosting>().FindAsync([postingId], ct));
        Rules.Version(posting.Version, input.ExpectedVersion);
        var applications = await db.Set<JobApplication>().Where(x => x.PostingId == postingId).OrderBy(x => x.Id).ToArrayAsync(ct);
        foreach (var application in applications) Screen(application, posting);
        await db.SaveChangesAsync(ct);
        return Dto(posting, applications.Length);
    }

    private static readonly string[] Decisions = ["Shortlisted", "Interview", "Rejected", "Hired"];

    /// <summary>A human decision. Rejection needs a reason; a hire needs an earlier interview or shortlist.</summary>
    public async Task<ApplicationDto> DecideAsync(Guid id, ApplicationDecisionInput input, CancellationToken ct)
    {
        await db.LockAsync<JobApplication>([id], ct);
        var application = Rules.Found(await db.Set<JobApplication>().FindAsync([id], ct));
        Apply(application, input.ExpectedVersion, input.Status, input.Note);
        await db.SaveChangesAsync(ct);
        return Dto(application);
    }

    public async Task<ApplicationDto[]> DecideManyAsync(Guid postingId, BulkDecisionInput input, CancellationToken ct)
    {
        Rules.Items(input.Items); Rules.Distinct(input.Items.Select(x => x.ApplicationId));
        await db.LockAsync<JobApplication>(input.Items.Select(x => x.ApplicationId), ct);
        var decided = new List<JobApplication>();
        foreach (var item in input.Items)
        {
            var application = Rules.Found(await db.Set<JobApplication>().FindAsync([item.ApplicationId], ct));
            Rules.Require(application.PostingId == postingId, "invalid_application", "Every application must belong to this posting.");
            Apply(application, item.ExpectedVersion, input.Status, input.Note);
            decided.Add(application);
        }
        await db.SaveChangesAsync(ct);
        return decided.Select(Dto).ToArray();
    }

    private static void Apply(JobApplication application, long expectedVersion, string status, string? note)
    {
        Rules.Version(application.Version, expectedVersion);
        Rules.Require(Decisions.Contains(status), "invalid_application_status", "Choose Shortlisted, Interview, Rejected or Hired.");
        Rules.Require(application.Status is not ("Rejected" or "Hired"), "application_closed", "A rejected or hired application cannot change.", 409);
        Rules.Require(status != "Hired" || application.Status is "Shortlisted" or "Interview", "invalid_application_status", "Only a shortlisted or interviewed candidate can be hired.", 409);
        var reason = Rules.OptionalText(note, 500);
        Rules.Require(status != "Rejected" || reason is not null, "reason_required", "A rejection needs a reason.");
        application.Status = status; application.DecisionNote = reason;
    }

    /// <summary>Schedules (or reschedules) an interview. Invitations leave through the outbox after commit.</summary>
    public async Task<ApplicationDto> ScheduleInterviewAsync(Guid id, InterviewInput input, CancellationToken ct)
    {
        await db.LockAsync<JobApplication>([id], ct);
        var application = Rules.Found(await db.Set<JobApplication>().FindAsync([id], ct));
        Rules.Version(application.Version, input.ExpectedVersion);
        Rules.Require(application.Status is not ("Rejected" or "Hired"), "application_closed", "A rejected or hired application cannot change.", 409);
        Rules.Require(input.Start.Offset == TimeSpan.Zero && input.Start > time.GetUtcNow(), "invalid_interview_time", "Choose a future time (UTC).");
        Rules.Require(input.DurationMinutes is >= 15 and <= 480, "invalid_interview_duration", "Interviews last 15 to 480 minutes.");
        Rules.Require(!input.CreateMeet || google.Enabled, "google_not_configured", "Google integration is not configured on the server.", 503);
        Rules.Require(!(input.EmailCandidate || input.CreateMeet) || application.Email is not null, "candidate_email_missing", "Add the candidate's e-mail address to send an invitation.");
        var posting = Rules.Found(await db.Set<JobPosting>().FindAsync([application.PostingId], ct));
        application.Status = "Interview";
        application.InterviewStart = input.Start; application.InterviewEnd = input.Start.AddMinutes(input.DurationMinutes);
        application.InterviewLocation = Rules.OptionalText(input.Location, 300); application.MeetingUrl = null;
        var title = $"Interview: {posting.Title}";
        var description = $"Interview with {application.CandidateName} for the {posting.Title} position.";
        if (input.CreateMeet)
            notifier.GoogleCalendar("InterviewMeeting", new OutboxWorker.MeetingRequest(application.Id, title, description, application.InterviewStart.Value, application.InterviewEnd.Value, application.Email));
        else if (input.EmailCandidate)
            notifier.ToAddress(application.Email, "InterviewInvitation", title,
                $"Dear {application.CandidateName},\nwe would like to invite you to an interview on {application.InterviewStart:dd MMM yyyy HH:mm} UTC ({input.DurationMinutes} minutes).\nLocation: {application.InterviewLocation ?? "to be confirmed"}",
                null, ("interview.ics", CalendarFile.Event(application.Id, title, description, application.InterviewStart.Value, application.InterviewEnd.Value, application.InterviewLocation, null, time.GetUtcNow())));
        await db.SaveChangesAsync(ct);
        return Dto(application);
    }

    /// <summary>Records the interviewer's score. Only an application in the Interview stage can be scored.</summary>
    public async Task<ApplicationDto> EvaluateAsync(Guid id, EvaluationInput input, CancellationToken ct)
    {
        await db.LockAsync<JobApplication>([id], ct);
        var application = Rules.Found(await db.Set<JobApplication>().FindAsync([id], ct));
        Rules.Version(application.Version, input.ExpectedVersion);
        Rules.Require(application.Status == "Interview", "invalid_application_status", "Only an application in the Interview stage can be scored.", 409);
        Rules.Require(input.Score is >= 1 and <= 5, "invalid_interview_score", "Score the interview from 1 to 5.");
        application.InterviewScore = input.Score;
        application.InterviewNote = Rules.OptionalText(input.Note, 160);
        await db.SaveChangesAsync(ct);
        return Dto(application);
    }

    public const string AnonymizedName = "Anonymized candidate";

    /// <summary>KVKK retention: clears name, e-mail, CV text and notes of rejected applications older than the cut-off.
    /// The uploaded file row is immutable in the database; once anonymized it is no longer served.</summary>
    public async Task<RetentionResult> AnonymizeAsync(RetentionInput input, CancellationToken ct)
    {
        Rules.Require(input.OlderThanDays is >= 30 and <= 3650, "invalid_retention", "Keep rejected applications for 30 to 3650 days.");
        var cutoff = time.GetUtcNow().AddDays(-input.OlderThanDays);
        var ids = await db.Set<JobApplication>().AsNoTracking()
            .Where(x => x.Status == "Rejected" && x.AnonymizedAt == null && x.CreatedAt < cutoff).Select(x => x.Id).Take(500).ToArrayAsync(ct);
        if (ids.Length == 0) return new(0);
        await db.LockAsync<JobApplication>(ids, ct);
        var rows = await db.Set<JobApplication>().Where(x => ids.Contains(x.Id)).ToListAsync(ct);
        var now = time.GetUtcNow();
        foreach (var x in rows)
        {
            x.CandidateName = AnonymizedName; x.Email = null; x.CvText = ""; x.DecisionNote = null;
            x.InterviewNote = null; x.InterviewLocation = null; x.MeetingUrl = null; x.AnonymizedAt = now;
        }
        await db.SaveChangesAsync(ct);
        return new(rows.Count);
    }

    public static KeywordRule[] Keywords(JobPosting posting) => JsonSerializer.Deserialize<KeywordRule[]>(posting.Keywords, Json) ?? [];
    public static JobPostingDto Dto(JobPosting x, int applications) => new(x.Id, x.Title, x.Description, x.Status, x.MinScore, Keywords(x), x.Version, x.CreatedAt, applications);
    public static ApplicationDto Dto(JobApplication x) => new(x.Id, x.PostingId, x.CandidateName, x.Email, x.FileName, x.FileSize, x.ExtractionStatus, x.Status, x.Score, x.Version, x.CreatedAt, x.Band, x.Recommendation, x.DecisionNote, x.InterviewStart, x.InterviewEnd, x.InterviewLocation, x.MeetingUrl, x.InterviewScore, x.InterviewNote, x.AnonymizedAt);
}
