using System.Net;
using System.Text.Json;
using Erp.Api.Platform;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.EntityFrameworkCore;
using Xunit;
using Erp.Api.Persistence;
using Erp.Contracts.Erp;

namespace Erp.Api.Tests;

[Trait("Category", "PostgreSQL")]
public sealed class PostgresCommerceRulesTests
{
    [PostgresFact]
    public async Task Credit_limit_blocks_orders_that_exceed_the_customer_exposure()
    {
        await using var f = await PostgresFixture.CreateAsync();
        var customer = await f.SendAsync<PartnerInput, EntityResult>("Sales Officer", "/api/v1/partners",
            new(null, null, "Customer", "TEST-LIMIT", "Synthetic limited customer", "demo", CreditLimit: 1000));
        // 5 × 100 + 20 % demo VAT = 600 fits; a second 600 order would reach 1200.
        await f.SendAsync<OrderInput, OrderDto>("Sales Officer", "/api/v1/orders", new(null, null, "TEST-SO-1", "Sales", customer.Id, [new(f.Raw, 5, 100, .2m)]));
        Assert.Equal(HttpStatusCode.Conflict, await f.StatusAsync("Sales Officer", "/api/v1/orders", new OrderInput(null, null, "TEST-SO-2", "Sales", customer.Id, [new(f.Raw, 5, 100, .2m)])));
        // A quote does not count until it is confirmed, and confirming it is checked too.
        var quote = await f.SendAsync<OrderInput, OrderDto>("Sales Officer", "/api/v1/orders", new(null, null, "TEST-Q-1", "Sales", customer.Id, [new(f.Raw, 5, 100, .2m)], Quote: true));
        Assert.Equal(HttpStatusCode.Conflict, await f.StatusAsync("Sales Officer", $"/api/v1/sales-orders/{quote.Id}/confirm", new VersionInput(quote.Version)));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, await f.StatusAsync("Purchasing Officer", "/api/v1/partners",
            new PartnerInput(null, null, "Supplier", "TEST-SUP-LIMIT", "Synthetic supplier", "demo", CreditLimit: 10)));
    }

    [PostgresFact]
    public async Task Expired_quote_cannot_be_confirmed_and_open_orders_can_be_cancelled()
    {
        await using var f = await PostgresFixture.CreateAsync();
        var customer = await f.SendAsync<PartnerInput, EntityResult>("Sales Officer", "/api/v1/partners", new(null, null, "Customer", "TEST-CUST", "Synthetic customer", "demo"));
        var quote = await f.SendAsync<OrderInput, OrderDto>("Sales Officer", "/api/v1/orders",
            new(null, null, "TEST-Q", "Sales", customer.Id, [new(f.Raw, 1, 10, .2m)], Quote: true, ValidUntil: DateOnly.FromDateTime(DateTime.UtcNow).AddDays(10)));
        Assert.NotNull(quote.ValidUntil);
        await f.Admin.Database.ExecuteSqlInterpolatedAsync($"UPDATE erp.orders SET valid_until = {DateOnly.FromDateTime(DateTime.UtcNow).AddDays(-1)} WHERE id = {quote.Id}");
        Assert.Equal(HttpStatusCode.Conflict, await f.StatusAsync("Sales Officer", $"/api/v1/sales-orders/{quote.Id}/confirm", new VersionInput(quote.Version)));

        var cancelled = await f.SendAsync<CancelInput, OrderDto>("Sales Officer", $"/api/v1/orders/{quote.Id}/cancel", new(quote.Version, "Customer withdrew"));
        Assert.Equal("Cancelled", cancelled.Status); Assert.Equal("Customer withdrew", cancelled.CancelReason);
        var audit = await f.Admin.Set<AuditEvent>().AsNoTracking().SingleAsync(x => x.Operation == "CancelOrder");
        Assert.Equal("OrderRecord", audit.TargetType); Assert.Equal(quote.Id, audit.TargetId);
        Assert.Contains("\"Status\":[\"Quote\",\"Cancelled\"]", audit.RedactedMetadata.Replace(" ", ""));
        Assert.Equal(HttpStatusCode.Conflict, await f.StatusAsync("Sales Officer", $"/api/v1/orders/{quote.Id}/cancel", new CancelInput(cancelled.Version, "Again")));
        // Purchasing cannot cancel a sales order.
        var order = await f.SendAsync<OrderInput, OrderDto>("Sales Officer", "/api/v1/orders", new(null, null, "TEST-SO", "Sales", customer.Id, [new(f.Raw, 1, 10, .2m)]));
        Assert.Equal(HttpStatusCode.Forbidden, await f.StatusAsync("Purchasing Officer", $"/api/v1/orders/{order.Id}/cancel", new CancelInput(order.Version, "Not mine")));
    }

    [PostgresFact]
    public async Task Delivered_order_cannot_be_cancelled()
    {
        await using var f = await PostgresFixture.CreateAsync(); await f.OpenStockAsync(f.Raw, 10, 10);
        var customer = await f.SendAsync<PartnerInput, EntityResult>("Sales Officer", "/api/v1/partners", new(null, null, "Customer", "TEST-CUST", "Synthetic customer", "demo"));
        var order = await f.SendAsync<OrderInput, OrderDto>("Sales Officer", "/api/v1/orders", new(null, null, "TEST-SO", "Sales", customer.Id, [new(f.Raw, 3, 20, .2m)]));
        using var sales = f.Client("Sales Officer");
        var detail = (await System.Net.Http.Json.HttpClientJsonExtensions.GetFromJsonAsync<OrderDetail>(sales, $"/api/v1/orders/{order.Id}"))!;
        var delivery = await f.SendAsync<FulfilmentInput, FulfilmentResult>("Warehouse Officer", $"/api/v1/sales-orders/{order.Id}/deliveries", new(order.Version, f.A, [new(detail.Lines[0].Id, 1)]));
        Assert.Equal(HttpStatusCode.Conflict, await f.StatusAsync("Sales Officer", $"/api/v1/orders/{order.Id}/cancel", new CancelInput(delivery.OrderVersion, "Too late")));
        Assert.Equal("Confirmed", (await f.Admin.Set<OrderRecord>().AsNoTracking().SingleAsync(x => x.Id == order.Id)).Status);
    }

    [PostgresFact]
    public async Task Credit_note_reduces_the_invoice_and_returns_goods_at_delivery_cost()
    {
        await using var f = await PostgresFixture.CreateAsync(); await f.OpenStockAsync(f.Raw, 10, 10);
        var customer = await f.SendAsync<PartnerInput, EntityResult>("Sales Officer", "/api/v1/partners", new(null, null, "Customer", "TEST-CUST", "Synthetic customer", "demo"));
        var order = await f.SendAsync<OrderInput, OrderDto>("Sales Officer", "/api/v1/orders", new(null, null, "TEST-SO", "Sales", customer.Id, [new(f.Raw, 3, 20, .2m)]));
        using var sales = f.Client("Sales Officer");
        var detail = (await System.Net.Http.Json.HttpClientJsonExtensions.GetFromJsonAsync<OrderDetail>(sales, $"/api/v1/orders/{order.Id}"))!;
        var delivery = await f.SendAsync<FulfilmentInput, FulfilmentResult>("Warehouse Officer", $"/api/v1/sales-orders/{order.Id}/deliveries", new(order.Version, f.A, [new(detail.Lines[0].Id, 3)]));
        var invoice = await f.SendAsync<InvoiceInput, InvoiceResult>("Accountant", "/api/v1/invoices", new("TEST-SINV", "Sale", customer.Id, order.Id, null, delivery.OrderVersion, [new(f.Raw, 3, 20, .2m)]));

        var note = await f.SendAsync<CreditNoteInput, CreditNoteResult>("Accountant", $"/api/v1/invoices/{invoice.Id}/credit-notes", new("TEST-CN-1", [new(f.Raw, 1)], "Damaged unit returned", f.A));
        Assert.Equal(24, note.Total); Assert.Equal(48, note.InvoiceOutstanding); Assert.NotNull(note.MovementId);
        var balance = await f.BalanceAsync(f.Raw); Assert.Equal(8, balance.Quantity); Assert.Equal(80, balance.InventoryValue);
        await using (var scope = f.Scope("Accountant"))
        {
            var reader = scope.ServiceProvider.GetRequiredService<AssistantPageReader>();
            var snapshot = await reader.ReadAsync(new("finance-reports", "receivables"), default);
            Assert.Equal(48m, JsonSerializer.SerializeToElement(snapshot.Data).GetProperty("total").GetDecimal());
            var vat = await reader.ReadAsync(new("finance-reports", "vat"), default);
            Assert.Equal(8m, JsonSerializer.SerializeToElement(vat.Data).GetProperty("net").GetDecimal());
            var flow = Assert.IsType<CashFlowDto>((await reader.ReadAsync(new("finance-reports", "cash"), default)).Data);
            Assert.Equal(48m, flow.Buckets.Sum(b => b.Receivables) + flow.LaterReceivables);
            var detailPage = await reader.ReadAsync(new("invoices", RecordId: invoice.Id), default);
            Assert.Equal(48m, JsonSerializer.SerializeToElement(detailPage.Data).GetProperty("outstanding").GetDecimal());
        }
        // More than the remaining invoiced quantity, or paying more than the reduced balance, is refused.
        Assert.Equal(HttpStatusCode.Conflict, await f.StatusAsync("Accountant", $"/api/v1/invoices/{invoice.Id}/credit-notes", new CreditNoteInput("TEST-CN-2", [new(f.Raw, 3)], "Too many", null)));
        Assert.Equal(HttpStatusCode.Conflict, await f.StatusAsync("Accountant", "/api/v1/payments", new PaymentInput(customer.Id, f.Cash, 72, [new(invoice.Id, 72)])));
        await f.SendAsync<PaymentInput, PaymentResult>("Accountant", "/api/v1/payments", new(customer.Id, f.Cash, 48, [new(invoice.Id, 48)]));
        Assert.Equal(HttpStatusCode.Forbidden, await f.StatusAsync("Sales Officer", $"/api/v1/invoices/{invoice.Id}/credit-notes", new CreditNoteInput("TEST-CN-3", [new(f.Raw, 1)], "No access", null)));
        await f.AssertIntegrityAsync();
    }
}
