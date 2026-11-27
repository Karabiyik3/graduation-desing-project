using System.Net;
using System.Net.Http.Json;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using Erp.Api.Modules;
using Erp.Api.Persistence;
using Erp.Contracts.Erp;

namespace Erp.Api.Tests;

[Trait("Category", "PostgreSQL")]
public sealed class PostgresIntegrationsTests
{
    private static async Task<int> DrainAsync(PostgresFixture f)
    {
        await using var scope = f.Services.CreateAsyncScope();
        return await OutboxWorker.RunOnceAsync(scope.ServiceProvider, default);
    }

    [PostgresFact]
    public async Task Business_events_queue_messages_in_the_same_transaction_only()
    {
        await using var f = await PostgresFixture.CreateAsync();
        var supplier = await f.SendAsync<PartnerInput, EntityResult>("Purchasing Officer", "/api/v1/partners", new(null, null, "Supplier", "OUT-SUP", "Synthetic supplier", "demo"));
        var po = await f.SendAsync<OrderInput, OrderDto>("Purchasing Officer", "/api/v1/orders", new(null, null, "OUT-PO", "Purchase", supplier.Id, [new(f.Raw, 1, 10, .2m)]));
        Assert.Equal(HttpStatusCode.Conflict, await f.StatusAsync("Purchasing Officer", $"/api/v1/purchase-orders/{po.Id}/submit", new VersionInput(po.Version + 5)));
        Assert.False(await f.Admin.Set<OutboxMessage>().AnyAsync());
        po = await f.SendAsync<VersionInput, OrderDto>("Purchasing Officer", $"/api/v1/purchase-orders/{po.Id}/submit", new(po.Version));
        var queued = await f.Admin.Set<OutboxMessage>().AsNoTracking().SingleAsync();
        Assert.Equal(("PurchaseSubmitted", "commerce.approve", "/purchasing/OUT-PO", "Pending"), (queued.Topic, queued.RecipientCapability, queued.Link, queued.Status));
        await f.SendAsync<DecisionInput, OrderDto>("Manager", $"/api/v1/purchase-orders/{po.Id}/decision", new(po.Version, true, "Within budget"));
        Assert.Equal(f.Subject("Purchasing Officer"), (await f.Admin.Set<OutboxMessage>().AsNoTracking().SingleAsync(x => x.Topic == "PurchaseDecided")).RecipientUserId);

        // Without Auth administration the worker cannot resolve user addresses: the message is skipped with a reason, never lost silently.
        Assert.Equal(2, await DrainAsync(f));
        Assert.All(await f.Admin.Set<OutboxMessage>().AsNoTracking().ToListAsync(), m => Assert.Equal(("Skipped", "no_recipient_address"), (m.Status, m.LastError)));
        Assert.Empty(f.Mail.Sent);
    }

    [PostgresFact]
    public async Task Approved_leave_carries_a_calendar_file_and_interviews_email_the_candidate()
    {
        await using var f = await PostgresFixture.CreateAsync();
        var leave = await f.SendAsync<LeaveInput, LeaveDto>("Employee", "/api/v1/me/leave-requests", new(new DateOnly(2026, 12, 7), new DateOnly(2026, 12, 8), "Annual"));
        Assert.Equal("hr.manage", (await f.Admin.Set<OutboxMessage>().AsNoTracking().SingleAsync(x => x.Topic == "LeaveRequested")).RecipientCapability);
        await f.SendAsync<DecisionInput, LeaveDto>("HR Officer", $"/api/v1/leave-requests/{leave.Id}/decision", new(leave.Version, true, "Enjoy"));
        var decided = await f.Admin.Set<OutboxMessage>().AsNoTracking().SingleAsync(x => x.Topic == "LeaveDecided");
        Assert.Equal(f.Subject("Employee"), decided.RecipientUserId);
        Assert.Contains("DTSTART;VALUE=DATE:20261207", decided.Attachment);

        var posting = await f.SendAsync<JobPostingInput, JobPostingDto>("HR Officer", "/api/v1/job-postings", new(null, null, "Analyst", "Synthetic", "Open", 0, [new("SQL", [], 3, false)]));
        var application = await f.SendAsync<ApplicationInput, ApplicationDto>("HR Officer", $"/api/v1/job-postings/{posting.Id}/applications",
            new("Synthetic Candidate", "candidate@example.invalid", "cv.txt", Convert.ToBase64String(Encoding.UTF8.GetBytes("Synthetic CV with SQL reporting experience."))));
        var start = new DateTimeOffset(2030, 1, 15, 7, 0, 0, TimeSpan.Zero);
        var path = $"/api/v1/applications/{application.Id}/interview";
        Assert.Equal(HttpStatusCode.ServiceUnavailable, await f.StatusAsync("HR Officer", path, new InterviewInput(application.Version, start, 45, null, true, false)));
        Assert.Equal(HttpStatusCode.Forbidden, await f.StatusAsync("Manager", path, new InterviewInput(application.Version, start, 45, null, false, true)));
        var scheduled = await f.SendAsync<InterviewInput, ApplicationDto>("HR Officer", path, new(application.Version, start, 45, "Meeting room 2", false, true));
        Assert.Equal(("Interview", start, start.AddMinutes(45)), (scheduled.Status, scheduled.InterviewStart!.Value, scheduled.InterviewEnd!.Value));

        await DrainAsync(f);
        var mail = Assert.Single(f.Mail.Sent);
        Assert.Equal("candidate@example.invalid", mail.To);
        Assert.Contains("DTSTART:20300115T070000Z", mail.Attachment);
        Assert.Equal("Sent", (await f.Admin.Set<OutboxMessage>().AsNoTracking().SingleAsync(x => x.Topic == "InterviewInvitation")).Status);
        using var auditor = f.Client("Manager");
        Assert.Contains("InterviewInvitation", await auditor.GetStringAsync("/api/v1/integrations/messages"));
    }

    [PostgresFact]
    public async Task Chat_webhook_receives_internal_events_but_never_candidate_mail()
    {
        var probe = new System.Net.Sockets.TcpListener(IPAddress.Loopback, 0);
        probe.Start();
        var port = ((IPEndPoint)probe.LocalEndpoint).Port;
        probe.Stop();
        using var listener = new HttpListener();
        listener.Prefixes.Add($"http://127.0.0.1:{port}/hook/");
        listener.Start();
        var received = new List<string>();
        var serving = Task.Run(async () =>
        {
            while (listener.IsListening)
            {
                HttpListenerContext context;
                try { context = await listener.GetContextAsync(); } catch (HttpListenerException) { return; } catch (ObjectDisposedException) { return; }
                using var reader = new StreamReader(context.Request.InputStream);
                var body = await reader.ReadToEndAsync();
                lock (received) received.Add(body);
                context.Response.StatusCode = 200; context.Response.Close();
            }
        });
        await using var f = await PostgresFixture.CreateAsync(new() { ["Integrations:ChatWebhookUrl"] = $"http://127.0.0.1:{port}/hook/", ["Integrations:AppBaseUrl"] = "http://erp.test" });
        var supplier = await f.SendAsync<PartnerInput, EntityResult>("Purchasing Officer", "/api/v1/partners", new(null, null, "Supplier", "HOOK-SUP", "Synthetic supplier", "demo"));
        var po = await f.SendAsync<OrderInput, OrderDto>("Purchasing Officer", "/api/v1/orders", new(null, null, "HOOK-PO", "Purchase", supplier.Id, [new(f.Raw, 1, 10, .2m)]));
        await f.SendAsync<VersionInput, OrderDto>("Purchasing Officer", $"/api/v1/purchase-orders/{po.Id}/submit", new(po.Version));
        var posting = await f.SendAsync<JobPostingInput, JobPostingDto>("HR Officer", "/api/v1/job-postings", new(null, null, "Analyst", "Synthetic", "Open", 0, [new("SQL", [], 3, false)]));
        var application = await f.SendAsync<ApplicationInput, ApplicationDto>("HR Officer", $"/api/v1/job-postings/{posting.Id}/applications",
            new("Private Candidate", "private@example.invalid", "cv.txt", Convert.ToBase64String(Encoding.UTF8.GetBytes("Synthetic CV with SQL reporting experience."))));
        await f.SendAsync<InterviewInput, ApplicationDto>("HR Officer", $"/api/v1/applications/{application.Id}/interview", new(application.Version, new DateTimeOffset(2030, 1, 15, 7, 0, 0, TimeSpan.Zero), 30, null, false, true));

        await DrainAsync(f);
        listener.Stop();
        await serving;
        var text = Assert.Single(received);
        Assert.Contains("Purchase HOOK-PO is waiting for your decision", text);
        Assert.Contains("http://erp.test/purchasing/HOOK-PO", text);
        Assert.DoesNotContain(received, x => x.Contains("Private Candidate") || x.Contains("Interview"));
    }
}
