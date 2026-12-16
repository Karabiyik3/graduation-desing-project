using Microsoft.EntityFrameworkCore;
using Erp.Api.Domain;
using Erp.Api.Persistence;

namespace Erp.Api.Modules;

/// <summary>
/// B20c retention: after the retention period, decided applications (Rejected/Hired, or on a closed posting) lose
/// their CV text, file bytes and contact details. Runs only as the local maintenance task with the migration
/// account, because the API runtime account deliberately cannot change CV files. Scores and decisions stay.
/// </summary>
public static class CvRetention
{
    public const string ConfigKey = "Recruitment:RetentionDays";
    public const int DefaultDays = 180;
    private static readonly string[] Decided = ["Rejected", "Hired"];

    public static async Task<int> AnonymizeAsync(ErpDbContext admin, int retentionDays, DateTimeOffset now, CancellationToken ct)
    {
        Rules.Require(retentionDays is >= 30 and <= 3650, "invalid_retention", "Retention must be between 30 and 3650 days.");
        var cutoff = now.AddDays(-retentionDays);
        var due = await (from a in admin.Set<JobApplication>()
                         join p in admin.Set<JobPosting>() on a.PostingId equals p.Id
                         where a.AnonymizedAt == null && a.CreatedAt < cutoff && (Decided.Contains(a.Status) || p.Status == "Closed")
                         select a.Id).ToListAsync(ct);
        if (due.Count == 0) return 0;

        await using var transaction = await admin.Database.BeginTransactionAsync(ct);
        // Applications first: the application_files trigger only allows erasing bytes of an anonymized application.
        await admin.Set<JobApplication>().Where(a => due.Contains(a.Id)).ExecuteUpdateAsync(s => s
            .SetProperty(a => a.CandidateName, "Anonymized candidate")
            .SetProperty(a => a.Email, (string?)null)
            .SetProperty(a => a.CvText, "")
            .SetProperty(a => a.FileName, "anonymized")
            .SetProperty(a => a.InterviewLocation, (string?)null)
            .SetProperty(a => a.MeetingUrl, (string?)null)
            .SetProperty(a => a.AnonymizedAt, now)
            .SetProperty(a => a.Version, a => a.Version + 1), ct);
        await admin.Set<ApplicationFile>().Where(f => due.Contains(f.ApplicationId))
            .ExecuteUpdateAsync(s => s.SetProperty(f => f.Content, Array.Empty<byte>()), ct);
        admin.Add(new AuditEvent { Operation = "AnonymizeCvs", TargetType = "JobApplication", Outcome = "Succeeded", OccurredAt = now,
            RedactedMetadata = "{\"count\":" + due.Count + ",\"retentionDays\":" + retentionDays + "}" });
        await admin.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return due.Count;
    }
}
