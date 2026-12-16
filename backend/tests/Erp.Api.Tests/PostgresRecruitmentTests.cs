using System.Net;
using System.Net.Http.Json;
using System.Text;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;
using Microsoft.EntityFrameworkCore;
using UglyToad.PdfPig.Writer;
using UglyToad.PdfPig.Fonts.Standard14Fonts;
using Xunit;
using Erp.Api.Persistence;
using Erp.Contracts.Erp;

namespace Erp.Api.Tests;

[Trait("Category", "PostgreSQL")]
public sealed class PostgresRecruitmentTests
{
    private static string Base64(byte[] bytes) => Convert.ToBase64String(bytes);

    private static byte[] Pdf(string text)
    {
        var builder = new PdfDocumentBuilder();
        var font = builder.AddStandard14Font(Standard14Font.Helvetica);
        builder.AddPage(UglyToad.PdfPig.Content.PageSize.A4).AddText(text, 12, new UglyToad.PdfPig.Core.PdfPoint(50, 700), font);
        return builder.Build();
    }

    private static byte[] Docx(string text)
    {
        using var stream = new MemoryStream();
        using (var document = WordprocessingDocument.Create(stream, WordprocessingDocumentType.Document))
        {
            var main = document.AddMainDocumentPart();
            main.Document = new Document(new Body(new Paragraph(new Run(new Text(text)))));
        }
        return stream.ToArray();
    }

    [PostgresFact]
    public async Task Hr_uploads_cvs_whose_text_is_extracted_audited_and_restricted_to_recruiters()
    {
        await using var f = await PostgresFixture.CreateAsync();
        using var manager = f.Client("Manager");
        Assert.Equal(HttpStatusCode.Forbidden, (await manager.GetAsync("/api/v1/job-postings")).StatusCode);

        var posting = await f.SendAsync<JobPostingInput, JobPostingDto>("HR Officer", "/api/v1/job-postings",
            new(null, null, "Backend developer", "Synthetic posting", "Open", 50, [new("C#", ["csharp"], 5, true), new("PostgreSQL", [], 3, false)]));
        Assert.Equal(2, posting.Keywords.Length);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, await f.StatusAsync("HR Officer", "/api/v1/job-postings", new JobPostingInput(null, null, "Bad", "x", "Open", 50, [new("C#", [], 9, false)])));

        var path = $"/api/v1/job-postings/{posting.Id}/applications";
        var txt = await f.SendAsync<ApplicationInput, ApplicationDto>("HR Officer", path, new("Candidate A", "a@example.invalid", "a.txt", Base64(Encoding.UTF8.GetBytes("Synthetic CV: five years of C# and PostgreSQL development."))));
        var pdf = await f.SendAsync<ApplicationInput, ApplicationDto>("HR Officer", path, new("Candidate B", null, "b.pdf", Base64(Pdf("Synthetic CV with Kubernetes and C sharp experience"))));
        var docx = await f.SendAsync<ApplicationInput, ApplicationDto>("HR Officer", path, new("Candidate C", null, "c.docx", Base64(Docx("Synthetic CV listing PostgreSQL administration skills"))));
        var broken = await f.SendAsync<ApplicationInput, ApplicationDto>("HR Officer", path, new("Candidate D", null, "d.pdf", Base64(Encoding.UTF8.GetBytes("not a pdf at all"))));
        Assert.Equal(("Extracted", "Extracted", "Extracted", "Unreadable"), (txt.ExtractionStatus, pdf.ExtractionStatus, docx.ExtractionStatus, broken.ExtractionStatus));

        Assert.Equal(HttpStatusCode.Conflict, await f.StatusAsync("HR Officer", path, new ApplicationInput("Copy", null, "copy.txt", Base64(Encoding.UTF8.GetBytes("Synthetic CV: five years of C# and PostgreSQL development.")))));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, await f.StatusAsync("HR Officer", path, new ApplicationInput("Exe", null, "x.exe", Base64([1, 2, 3]))));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, await f.StatusAsync("HR Officer", path, new ApplicationInput("Big", null, "big.txt", Base64(new byte[2 * 1024 * 1024 + 1]))));

        using var hr = f.Client("HR Officer");
        var detail = (await hr.GetFromJsonAsync<ApplicationDetail>($"/api/v1/applications/{pdf.Id}"))!;
        Assert.Contains("Kubernetes", detail.CvText);
        Assert.Contains("PostgreSQL", (await hr.GetFromJsonAsync<ApplicationDetail>($"/api/v1/applications/{docx.Id}"))!.CvText);
        Assert.Equal(Encoding.UTF8.GetBytes("Synthetic CV: five years of C# and PostgreSQL development."), await hr.GetByteArrayAsync($"/api/v1/applications/{txt.Id}/file"));
        Assert.Equal(HttpStatusCode.Forbidden, (await manager.GetAsync($"/api/v1/applications/{pdf.Id}")).StatusCode);
        Assert.Equal(2, await f.Admin.Set<AuditEvent>().CountAsync(x => x.Operation == "ReadApplication" && x.Outcome == "Succeeded"));
        Assert.Equal(4, (await hr.GetFromJsonAsync<PageDto<ApplicationDto>>(path))!.Items.Length);

        var closed = await f.SendAsync<JobPostingInput, JobPostingDto>("HR Officer", $"/api/v1/job-postings/{posting.Id}",
            new(posting.Id, posting.Version, posting.Title, posting.Description, "Closed", 50, posting.Keywords), method: HttpMethod.Put);
        Assert.Equal(4, closed.Applications);
        Assert.Equal(HttpStatusCode.Conflict, await f.StatusAsync("HR Officer", path, new ApplicationInput("Late", null, "late.txt", Base64(Encoding.UTF8.GetBytes("Synthetic late CV with enough letters")))));
    }

    [PostgresFact]
    public async Task Cvs_are_scored_ranked_rescreened_and_decided_by_hr_only()
    {
        await using var f = await PostgresFixture.CreateAsync();
        var posting = await f.SendAsync<JobPostingInput, JobPostingDto>("HR Officer", "/api/v1/job-postings",
            new(null, null, "Backend developer", "Synthetic", "Open", 50, [new("C#", ["csharp"], 5, true), new("PostgreSQL", [], 3, false), new("Docker", [], 2, false)]));
        var path = $"/api/v1/job-postings/{posting.Id}/applications";
        async Task<ApplicationDto> Upload(string name, string text) =>
            await f.SendAsync<ApplicationInput, ApplicationDto>("HR Officer", path, new(name, null, name + ".txt", Base64(Encoding.UTF8.GetBytes(text))));
        var strong = await Upload("Strong", "Synthetic CV: C#, PostgreSQL and Docker in production.");
        var medium = await Upload("Medium", "Synthetic CV: csharp services packaged with Docker images.");
        var none = await Upload("None", "Synthetic CV about gardening, cooking and travel writing.");
        Assert.Equal((100m, "Strong", "Review", "Screened"), (strong.Score!.Value, strong.Band, strong.Recommendation, strong.Status));
        Assert.Equal((70m, "Medium"), (medium.Score!.Value, medium.Band));
        Assert.Equal((0m, "EliminationCandidate", "Screened"), (none.Score!.Value, none.Recommendation, none.Status));

        using var hr = f.Client("HR Officer");
        var ranked = (await hr.GetFromJsonAsync<PageDto<ApplicationDto>>(path))!.Items;
        Assert.Equal(["Strong", "Medium", "None"], ranked.Select(x => x.CandidateName));
        var detail = (await hr.GetFromJsonAsync<ApplicationDetail>($"/api/v1/applications/{medium.Id}"))!;
        Assert.Equal(["PostgreSQL"], detail.Screening!.Missing);
        Assert.Contains(detail.Screening.Matched, m => m.Term == "csharp");

        var current = await f.Admin.Set<JobPosting>().AsNoTracking().SingleAsync(x => x.Id == posting.Id);
        await f.SendAsync<JobPostingInput, JobPostingDto>("HR Officer", $"/api/v1/job-postings/{posting.Id}",
            new(posting.Id, current.Version, posting.Title, posting.Description, "Open", 50, [new("C#", ["csharp"], 5, true), new("Docker", [], 5, false)]), method: HttpMethod.Put);
        var rescored = await f.Admin.Set<JobApplication>().AsNoTracking().SingleAsync(x => x.Id == medium.Id);
        Assert.Equal((100m, "Strong"), (rescored.Score!.Value, rescored.Band));
        Assert.Equal(2, await f.Admin.Set<ScreeningResult>().CountAsync(x => x.ApplicationId == medium.Id));

        var decision = $"/api/v1/applications/{none.Id}/decision";
        var noneVersion = (await f.Admin.Set<JobApplication>().AsNoTracking().SingleAsync(x => x.Id == none.Id)).Version;
        Assert.Equal(HttpStatusCode.UnprocessableEntity, await f.StatusAsync("HR Officer", decision, new ApplicationDecisionInput(noneVersion, "Rejected", null)));
        Assert.Equal(HttpStatusCode.Conflict, await f.StatusAsync("HR Officer", decision, new ApplicationDecisionInput(noneVersion - 1, "Rejected", "No match")));
        Assert.Equal(HttpStatusCode.Forbidden, await f.StatusAsync("Manager", decision, new ApplicationDecisionInput(noneVersion, "Rejected", "No match")));
        var rejected = await f.SendAsync<BulkDecisionInput, ApplicationDto[]>("HR Officer", $"/api/v1/job-postings/{posting.Id}/decisions",
            new([new(none.Id, noneVersion)], "Rejected", "No required keyword"));
        Assert.Equal(("Rejected", "No required keyword"), (rejected[0].Status, rejected[0].DecisionNote));
        Assert.Equal(HttpStatusCode.Conflict, await f.StatusAsync("HR Officer", decision, new ApplicationDecisionInput(rejected[0].Version, "Shortlisted", null)));

        var strongVersion = (await f.Admin.Set<JobApplication>().AsNoTracking().SingleAsync(x => x.Id == strong.Id)).Version;
        Assert.Equal(HttpStatusCode.Conflict, await f.StatusAsync("HR Officer", $"/api/v1/applications/{strong.Id}/decision", new ApplicationDecisionInput(strongVersion, "Hired", null)));
        var shortlisted = await f.SendAsync<ApplicationDecisionInput, ApplicationDto>("HR Officer", $"/api/v1/applications/{strong.Id}/decision", new(strongVersion, "Shortlisted", null));
        var hired = await f.SendAsync<ApplicationDecisionInput, ApplicationDto>("HR Officer", $"/api/v1/applications/{strong.Id}/decision", new(shortlisted.Version, "Hired", "Offer accepted"));
        Assert.Equal("Hired", hired.Status);
    }
    [PostgresFact]
    public async Task Interview_is_scored_and_old_rejections_are_anonymized()
    {
        await using var f = await PostgresFixture.CreateAsync();
        var posting = await f.SendAsync<JobPostingInput, JobPostingDto>("HR Officer", "/api/v1/job-postings", new(null, null, "Analyst", "Synthetic", "Open", 0, [new("SQL", [], 3, false)]));
        var path = $"/api/v1/job-postings/{posting.Id}/applications";
        async Task<ApplicationDto> Upload(string name) =>
            await f.SendAsync<ApplicationInput, ApplicationDto>("HR Officer", path, new(name, name.ToLowerInvariant() + "@example.test", name + ".txt", Base64(Encoding.UTF8.GetBytes("Synthetic CV: SQL reports for " + name))));
        var kept = await Upload("Kept"); var old = await Upload("Old");

        // Scoring needs the Interview stage and a 1-5 score.
        Assert.Equal(HttpStatusCode.Conflict, await f.StatusAsync("HR Officer", $"/api/v1/applications/{kept.Id}/evaluation", new EvaluationInput(kept.Version, 4, null)));
        var interview = await f.SendAsync<ApplicationDecisionInput, ApplicationDto>("HR Officer", $"/api/v1/applications/{kept.Id}/decision", new(kept.Version, "Interview", null));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, await f.StatusAsync("HR Officer", $"/api/v1/applications/{kept.Id}/evaluation", new EvaluationInput(interview.Version, 6, null)));
        var scored = await f.SendAsync<EvaluationInput, ApplicationDto>("HR Officer", $"/api/v1/applications/{kept.Id}/evaluation", new(interview.Version, 4, "Clear answers"));
        Assert.Equal((4, "Clear answers"), (scored.InterviewScore, scored.InterviewNote));

        await f.SendAsync<ApplicationDecisionInput, ApplicationDto>("HR Officer", $"/api/v1/applications/{old.Id}/decision", new(old.Version, "Rejected", "Missing experience"));
        await f.Admin.Database.ExecuteSqlInterpolatedAsync($"UPDATE erp.job_applications SET created_at = {DateTimeOffset.UtcNow.AddDays(-400)} WHERE id = {old.Id}");
        Assert.Equal(HttpStatusCode.UnprocessableEntity, await f.StatusAsync("HR Officer", "/api/v1/applications/anonymize", new RetentionInput(5)));
        var result = await f.SendAsync<RetentionInput, RetentionResult>("HR Officer", "/api/v1/applications/anonymize", new(365));
        Assert.Equal(1, result.Anonymized);
        var row = await f.Admin.Set<JobApplication>().AsNoTracking().SingleAsync(x => x.Id == old.Id);
        Assert.Equal(("Anonymized candidate", null, "", null), (row.CandidateName, row.Email, row.CvText, row.DecisionNote));
        Assert.NotNull(row.AnonymizedAt);
        Assert.Equal("Kept", (await f.Admin.Set<JobApplication>().AsNoTracking().SingleAsync(x => x.Id == kept.Id)).CandidateName);
        using var hr = f.Client("HR Officer");
        Assert.Equal(HttpStatusCode.Gone, (await hr.GetAsync($"/api/v1/applications/{old.Id}/file")).StatusCode);
        Assert.Equal(0, (await f.SendAsync<RetentionInput, RetentionResult>("HR Officer", "/api/v1/applications/anonymize", new(365))).Anonymized);
    }
}
