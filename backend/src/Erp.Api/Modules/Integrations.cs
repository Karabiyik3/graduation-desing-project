using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Net.Mail;
using System.Text;
using System.Text.Json;
using System.Xml.Linq;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Erp.Api.Configuration;
using Erp.Api.Domain;
using Erp.Api.Identity;
using Erp.Api.Persistence;

namespace Erp.Api.Modules;

/// <summary>
/// Adds outbound messages to the caller's unit of work. Nothing is sent here: the outbox worker sends after commit,
/// so a slow or failing mail server never blocks or rolls back a business transaction.
/// </summary>
public sealed class Notifier(ErpDbContext db, IOptions<IntegrationOptions> options, TimeProvider time)
{
    public void ToUser(Guid? userId, string topic, string subject, string body, string? link = null, (string Name, string Content)? attachment = null)
    {
        if (userId is null) return;
        Add(new() { RecipientUserId = userId, Topic = topic, Subject = subject, Body = body, Link = link }, attachment);
    }

    public void ToCapability(string capability, string topic, string subject, string body, string? link = null) =>
        Add(new() { RecipientCapability = capability, Topic = topic, Subject = subject, Body = body, Link = link }, null);

    public void ToAddress(string? email, string topic, string subject, string body, string? link = null, (string Name, string Content)? attachment = null)
    {
        if (string.IsNullOrWhiteSpace(email)) return;
        Add(new() { RecipientEmail = email, Topic = topic, Subject = subject, Body = body, Link = link }, attachment);
    }

    public void GoogleCalendar(string topic, object request) =>
        db.Add(new OutboxMessage { Channel = "GoogleCalendar", Topic = topic, Subject = topic, Body = JsonSerializer.Serialize(request), NextAttemptAt = time.GetUtcNow() });

    private void Add(OutboxMessage message, (string Name, string Content)? attachment)
    {
        message.NextAttemptAt = time.GetUtcNow();
        if (attachment is { } file) { message.AttachmentName = file.Name; message.Attachment = file.Content; }
        db.Add(message);
        // A short chat notification mirrors internal events; candidate e-mails stay private.
        if (!string.IsNullOrWhiteSpace(options.Value.ChatWebhookUrl) && message.RecipientEmail is null)
            db.Add(new OutboxMessage { Channel = "Webhook", Topic = message.Topic, Subject = message.Subject, Body = message.Subject, Link = message.Link, NextAttemptAt = time.GetUtcNow() });
    }
}

/// <summary>RFC 5545 calendar file that Google Calendar, Outlook and Apple Calendar all import.</summary>
public static class CalendarFile
{
    public static string Event(Guid uid, string summary, string description, DateTimeOffset start, DateTimeOffset end, string? location, string? url, DateTimeOffset stamp) =>
        Wrap(uid, summary, description, $"DTSTART:{Utc(start)}\r\nDTEND:{Utc(end)}\r\n", location, url, stamp);

    public static string AllDay(Guid uid, string summary, string description, DateOnly first, DateOnly last, DateTimeOffset stamp) =>
        Wrap(uid, summary, description, $"DTSTART;VALUE=DATE:{first:yyyyMMdd}\r\nDTEND;VALUE=DATE:{last.AddDays(1):yyyyMMdd}\r\n", null, null, stamp);

    private static string Wrap(Guid uid, string summary, string description, string when, string? location, string? url, DateTimeOffset stamp)
    {
        var text = new StringBuilder("BEGIN:VCALENDAR\r\nVERSION:2.0\r\nPRODID:-//AI Assisted ERP//EN\r\nCALSCALE:GREGORIAN\r\nMETHOD:PUBLISH\r\nBEGIN:VEVENT\r\n");
        text.Append($"UID:{uid:N}@erp.invalid\r\nDTSTAMP:{Utc(stamp)}\r\n").Append(when);
        text.Append($"SUMMARY:{Escape(summary)}\r\nDESCRIPTION:{Escape(description)}\r\n");
        if (!string.IsNullOrWhiteSpace(location)) text.Append($"LOCATION:{Escape(location)}\r\n");
        if (!string.IsNullOrWhiteSpace(url)) text.Append($"URL:{url}\r\n");
        return text.Append("END:VEVENT\r\nEND:VCALENDAR\r\n").ToString();
    }

    private static string Utc(DateTimeOffset value) => value.UtcDateTime.ToString("yyyyMMdd'T'HHmmss'Z'", CultureInfo.InvariantCulture);
    public static string Escape(string value) => value.Replace("\\", "\\\\").Replace(";", "\\;").Replace(",", "\\,").Replace("\r", "").Replace("\n", "\\n");
}

public interface IMailSender
{
    bool Enabled { get; }
    Task SendAsync(string to, string subject, string text, string html, (string Name, string Content)? attachment, CancellationToken ct);
}

public sealed class SmtpMailSender(IOptions<IntegrationOptions> options) : IMailSender
{
    public bool Enabled => options.Value.Smtp.Enabled;

    public async Task SendAsync(string to, string subject, string text, string html, (string Name, string Content)? attachment, CancellationToken ct)
    {
        var smtp = options.Value.Smtp;
        using var message = new MailMessage(new MailAddress(smtp.From, "AI Assisted ERP"), new MailAddress(to)) { Subject = subject, Body = text, BodyEncoding = Encoding.UTF8, SubjectEncoding = Encoding.UTF8 };
        message.AlternateViews.Add(AlternateView.CreateAlternateViewFromString(html, Encoding.UTF8, "text/html"));
        if (attachment is { } file)
            message.Attachments.Add(new Attachment(new MemoryStream(Encoding.UTF8.GetBytes(file.Content)), file.Name, "text/calendar"));
        using var client = new SmtpClient(smtp.Host, smtp.Port) { EnableSsl = smtp.UseTls, Timeout = 10_000 };
        if (!string.IsNullOrEmpty(smtp.UserName)) client.Credentials = new NetworkCredential(smtp.UserName, smtp.Password);
        await client.SendMailAsync(message, ct);
    }
}

/// <summary>Google Calendar (with Meet) and Sheets over plain REST, using the organiser's offline refresh token.</summary>
public sealed class GoogleClient(IHttpClientFactory clients, IOptions<IntegrationOptions> options)
{
    public bool Enabled => options.Value.Google.Enabled;

    private async Task<HttpClient> ClientAsync(CancellationToken ct)
    {
        var google = options.Value.Google;
        Rules.Require(google.Enabled, "google_not_configured", "Google integration is not configured on the server.", 503);
        var http = clients.CreateClient("Google");
        using var token = await http.PostAsync("https://oauth2.googleapis.com/token", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["client_id"] = google.ClientId!, ["client_secret"] = google.ClientSecret!, ["refresh_token"] = google.RefreshToken!, ["grant_type"] = "refresh_token",
        }), ct);
        Rules.Require(token.IsSuccessStatusCode, "google_auth_failed", "Google rejected the configured credentials.", 503);
        using var json = JsonDocument.Parse(await token.Content.ReadAsStringAsync(ct));
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", json.RootElement.GetProperty("access_token").GetString());
        return http;
    }

    /// <summary>Creates an event with a Meet link; Google e-mails the invitation to the attendee. Returns the Meet URL.</summary>
    public async Task<string?> CreateMeetingAsync(string summary, string description, DateTimeOffset start, DateTimeOffset end, string? attendee, CancellationToken ct)
    {
        var http = await ClientAsync(ct);
        var calendar = Uri.EscapeDataString(options.Value.Google.CalendarId);
        var body = new
        {
            summary, description,
            start = new { dateTime = start.ToString("o") }, end = new { dateTime = end.ToString("o") },
            attendees = attendee is null ? Array.Empty<object>() : [new { email = attendee }],
            conferenceData = new { createRequest = new { requestId = Guid.NewGuid().ToString("N"), conferenceSolutionKey = new { type = "hangoutsMeet" } } },
        };
        using var response = await http.PostAsJsonAsync($"https://www.googleapis.com/calendar/v3/calendars/{calendar}/events?conferenceDataVersion=1&sendUpdates=all", body, ct);
        Rules.Require(response.IsSuccessStatusCode, "google_calendar_failed", $"Google Calendar returned {(int)response.StatusCode}.", 503);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
        return json.RootElement.TryGetProperty("hangoutLink", out var link) ? link.GetString() : null;
    }

    /// <summary>Creates a spreadsheet owned by the organiser account and returns its URL.</summary>
    public async Task<string> CreateSheetAsync(string title, string[][] rows, CancellationToken ct)
    {
        var http = await ClientAsync(ct);
        using var created = await http.PostAsJsonAsync("https://sheets.googleapis.com/v4/spreadsheets", new { properties = new { title } }, ct);
        Rules.Require(created.IsSuccessStatusCode, "google_sheets_failed", $"Google Sheets returned {(int)created.StatusCode}.", 503);
        using var json = JsonDocument.Parse(await created.Content.ReadAsStringAsync(ct));
        var id = json.RootElement.GetProperty("spreadsheetId").GetString()!;
        using var filled = await http.PutAsJsonAsync($"https://sheets.googleapis.com/v4/spreadsheets/{id}/values/A1?valueInputOption=RAW", new { values = rows }, ct);
        Rules.Require(filled.IsSuccessStatusCode, "google_sheets_failed", $"Google Sheets returned {(int)filled.StatusCode}.", 503);
        return json.RootElement.GetProperty("spreadsheetUrl").GetString()!;
    }
}

public sealed record ExchangeRate(string Code, string Name, decimal? Buying, decimal? Selling);
public sealed record ExchangeRates(DateOnly Date, ExchangeRate[] Rates, string Source);

/// <summary>Daily indicative rates published by the Central Bank of the Republic of Türkiye (no data is sent).</summary>
public sealed class ExchangeRateService(IHttpClientFactory clients, IOptions<IntegrationOptions> options, TimeProvider time)
{
    private static readonly string[] Codes = ["USD", "EUR", "GBP", "CHF", "JPY"];
    private static readonly SemaphoreSlim Gate = new(1, 1);
    private static (DateTimeOffset At, ExchangeRates Rates)? cache;

    public async Task<ExchangeRates> GetAsync(CancellationToken ct)
    {
        Rules.Require(options.Value.ExchangeRates, "exchange_rates_disabled", "Exchange rates are disabled.", 503);
        if (cache is { } hit && time.GetUtcNow() - hit.At < TimeSpan.FromHours(1)) return hit.Rates;
        await Gate.WaitAsync(ct);
        try
        {
            if (cache is { } fresh && time.GetUtcNow() - fresh.At < TimeSpan.FromHours(1)) return fresh.Rates;
            string xml;
            try { xml = await clients.CreateClient("Tcmb").GetStringAsync("https://www.tcmb.gov.tr/kurlar/today.xml", ct); }
            catch (HttpRequestException) { throw new DomainException(503, "exchange_rates_unavailable", "The central bank rate service is unavailable."); }
            var rates = Parse(xml);
            cache = (time.GetUtcNow(), rates);
            return rates;
        }
        finally { Gate.Release(); }
    }

    public static ExchangeRates Parse(string xml)
    {
        var root = XDocument.Parse(xml).Root!;
        var date = DateOnly.ParseExact((string?)root.Attribute("Date") ?? "01/01/2000", "MM/dd/yyyy", CultureInfo.InvariantCulture);
        static decimal? Value(XElement currency, string name) =>
            decimal.TryParse((string?)currency.Element(name), NumberStyles.Number, CultureInfo.InvariantCulture, out var value) ? value : null;
        var rates = root.Elements("Currency").Where(c => Codes.Contains((string?)c.Attribute("CurrencyCode")))
            .Select(c => (Code: (string)c.Attribute("CurrencyCode")!, Unit: int.TryParse((string?)c.Element("Unit"), out var unit) ? unit : 1, Element: c))
            .Select(x => new ExchangeRate(x.Code, (string?)x.Element.Element("CurrencyName") ?? x.Code, Value(x.Element, "ForexBuying") / x.Unit, Value(x.Element, "ForexSelling") / x.Unit))
            .OrderBy(x => Array.IndexOf(Codes, x.Code)).ToArray();
        return new(date, rates, "TCMB indicative rates");
    }
}

/// <summary>Sends committed outbox messages with retries, and queues the weekly management digest.</summary>
public sealed class OutboxWorker(IServiceScopeFactory scopes, IOptions<IntegrationOptions> integration, IOptions<ErpOptions> erp, TimeProvider time, ILogger<OutboxWorker> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!erp.Value.Enabled || !integration.Value.RunWorker) return;
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                await QueueDigestAsync(scope.ServiceProvider, stoppingToken);
                await RunOnceAsync(scope.ServiceProvider, stoppingToken);
            }
            catch (Exception error) when (error is not OperationCanceledException)
            {
                // Type only: message contents and recipients are personal data.
                log.LogWarning("Outbox cycle failed: {Error}", error.GetType().Name);
            }
            await Task.Delay(TimeSpan.FromSeconds(10), stoppingToken);
        }
    }

    public static async Task<int> RunOnceAsync(IServiceProvider services, CancellationToken ct)
    {
        var db = services.GetRequiredService<ErpDbContext>();
        var mail = services.GetRequiredService<IMailSender>();
        var google = services.GetRequiredService<GoogleClient>();
        var options = services.GetRequiredService<IOptions<IntegrationOptions>>().Value;
        var identity = services.GetRequiredService<IdentityService>();
        var clock = services.GetRequiredService<TimeProvider>();
        var http = services.GetRequiredService<IHttpClientFactory>();
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var batch = await db.Set<OutboxMessage>().FromSqlRaw(
            "SELECT * FROM erp.outbox_messages WHERE status = 'Pending' AND next_attempt_at <= now() ORDER BY created_at LIMIT 20 FOR UPDATE SKIP LOCKED").ToListAsync(ct);
        if (batch.Count == 0) { await transaction.CommitAsync(ct); return 0; }
        IReadOnlyDictionary<Guid, string>? emails = null;
        foreach (var message in batch)
        {
            try
            {
                switch (message.Channel)
                {
                    case "Email":
                        if (!mail.Enabled) { Finish(message, "Skipped", "smtp_not_configured", clock); continue; }
                        emails ??= await identity.EmailsAsync(ct);
                        var to = await RecipientsAsync(db, message, emails, ct);
                        if (to.Length == 0) { Finish(message, "Skipped", "no_recipient_address", clock); continue; }
                        var link = message.Link is null ? null : options.AppBaseUrl.TrimEnd('/') + message.Link;
                        foreach (var address in to)
                            await mail.SendAsync(address, message.Subject, Text(message.Body, link), Html(message.Subject, message.Body, link),
                                message.Attachment is null ? null : (message.AttachmentName ?? "event.ics", message.Attachment), ct);
                        Finish(message, "Sent", null, clock);
                        break;
                    case "Webhook":
                        if (string.IsNullOrWhiteSpace(options.ChatWebhookUrl)) { Finish(message, "Skipped", "webhook_not_configured", clock); continue; }
                        var text = message.Link is null ? message.Subject : $"{message.Subject} — {options.AppBaseUrl.TrimEnd('/')}{message.Link}";
                        using (var response = await http.CreateClient("Webhook").PostAsJsonAsync(options.ChatWebhookUrl, new { text }, ct))
                            if (!response.IsSuccessStatusCode) throw new HttpRequestException($"webhook_{(int)response.StatusCode}");
                        Finish(message, "Sent", null, clock);
                        break;
                    case "GoogleCalendar":
                        if (!google.Enabled) { Finish(message, "Skipped", "google_not_configured", clock); continue; }
                        var request = JsonSerializer.Deserialize<MeetingRequest>(message.Body)!;
                        var meet = await google.CreateMeetingAsync(request.Summary, request.Description, request.Start, request.End, request.Attendee, ct);
                        var application = await db.Set<JobApplication>().FindAsync([request.ApplicationId], ct);
                        if (application is not null && meet is not null) application.MeetingUrl = meet;
                        Finish(message, "Sent", null, clock);
                        break;
                }
            }
            catch (Exception error) when (error is not OperationCanceledException)
            {
                message.Attempts++;
                message.LastError = error is DomainException domain ? domain.Code : error.GetType().Name;
                if (message.Attempts >= 5) message.Status = "Failed";
                else message.NextAttemptAt = clock.GetUtcNow().AddMinutes(Math.Pow(2, message.Attempts));
            }
        }
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return batch.Count;
    }

    public sealed record MeetingRequest(Guid ApplicationId, string Summary, string Description, DateTimeOffset Start, DateTimeOffset End, string? Attendee);

    private static void Finish(OutboxMessage message, string status, string? reason, TimeProvider clock)
    {
        message.Status = status; message.LastError = reason;
        if (status == "Sent") message.SentAt = clock.GetUtcNow();
    }

    private static async Task<string[]> RecipientsAsync(ErpDbContext db, OutboxMessage message, IReadOnlyDictionary<Guid, string> emails, CancellationToken ct)
    {
        if (message.RecipientEmail is not null) return [message.RecipientEmail];
        Guid[] users;
        if (message.RecipientUserId is { } user) users = [user];
        else
            users = await (from userRole in db.Set<UserRole>() join rp in db.Set<RolePermission>() on userRole.RoleId equals rp.RoleId
                           join permission in db.Set<Permission>() on rp.PermissionId equals permission.Id
                           join appUser in db.Set<AppUser>() on userRole.UserId equals appUser.Id
                           where permission.Code == message.RecipientCapability && appUser.Active select appUser.Id).Distinct().ToArrayAsync(ct);
        return users.Select(id => emails.GetValueOrDefault(id)).Where(x => x is not null).Select(x => x!).Distinct().ToArray();
    }

    private static string Text(string body, string? link) => link is null ? body : $"{body}\n\nOpen in ERP: {link}";

    private static string Html(string subject, string body, string? link)
    {
        var paragraphs = string.Join("", body.Split('\n').Select(line => $"<p style=\"margin:0 0 10px\">{WebUtility.HtmlEncode(line)}</p>"));
        var button = link is null ? "" : $"<p style=\"margin:18px 0 0\"><a href=\"{WebUtility.HtmlEncode(link)}\" style=\"background:#0f5c4d;color:#fff;padding:10px 16px;border-radius:6px;text-decoration:none\">Open in ERP</a></p>";
        return $"<div style=\"font-family:Arial,sans-serif;font-size:14px;color:#1b2421;max-width:560px\"><h2 style=\"font-size:17px;margin:0 0 14px\">{WebUtility.HtmlEncode(subject)}</h2>{paragraphs}{button}<p style=\"margin:24px 0 0;color:#5d6864;font-size:12px\">AI Assisted ERP · synthetic demo data</p></div>";
    }

    /// <summary>Once per week (Monday from 08:00 server time) managers get a short summary with links.</summary>
    private async Task QueueDigestAsync(IServiceProvider services, CancellationToken ct)
    {
        var now = time.GetLocalNow();
        if (!integration.Value.WeeklyDigest || now.DayOfWeek != DayOfWeek.Monday || now.Hour < 8) return;
        var db = services.GetRequiredService<ErpDbContext>();
        var since = new DateTimeOffset(now.Date, now.Offset).ToUniversalTime();
        if (await db.Set<OutboxMessage>().AnyAsync(x => x.Topic == "WeeklyDigest" && x.CreatedAt >= since, ct)) return;
        var today = DateOnly.FromDateTime(now.Date);
        var pending = await db.Set<OrderRecord>().CountAsync(x => x.Status == "PendingApproval", ct);
        var overdue = await db.Set<Invoice>().CountAsync(x => x.DueDate < today && x.Total > db.Set<Allocation>().Where(a => a.InvoiceId == x.Id).Sum(a => a.Amount) + db.Set<CreditNote>().Where(c => c.InvoiceId == x.Id).Sum(c => c.Total), ct);
        var low = await (from balance in db.Set<StockBalance>() group balance by balance.ProductId into g join product in db.Set<Product>() on g.Key equals product.Id
                         where product.Active && g.Sum(x => x.Quantity) <= product.ReorderLevel select g.Key).CountAsync(ct);
        services.GetRequiredService<Notifier>().ToCapability(Capabilities.Approve, "WeeklyDigest", $"Weekly ERP summary · {today:dd MMM yyyy}",
            $"Purchases awaiting approval: {pending}\nOverdue invoices: {overdue}\nProducts at or below reorder level: {low}", "/");
        await db.SaveChangesAsync(ct);
    }
}
