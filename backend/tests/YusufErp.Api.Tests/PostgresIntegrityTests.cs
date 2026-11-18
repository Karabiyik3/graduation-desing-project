using System.Net;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Xunit;
using YusufErp.Api.Identity;
using YusufErp.Api.Modules;
using YusufErp.Api.Persistence;
using YusufErp.Api.Platform;
using YusufErp.Contracts.Erp;

namespace YusufErp.Api.Tests;

[Trait("Category", "PostgreSQL")]
public sealed class PostgresIntegrityTests
{
    [PostgresFact]
    public async Task Runtime_cannot_edit_the_posted_ledger_or_change_schema()
    {
        await using var f = await PostgresFixture.CreateAsync(); await f.OpenStockAsync(f.Raw, 10, 10);
        await using var connection = await f.RuntimeAsync();
        foreach (var sql in new[] { "UPDATE erp.stock_lines SET signed_value = signed_value + 1", "DELETE FROM erp.journal_lines", "CREATE TABLE erp.unauthorized_table(id integer)" })
        {
            await using var command = new NpgsqlCommand(sql, connection);
            var error = await Assert.ThrowsAsync<PostgresException>(async () => { await command.ExecuteNonQueryAsync(); });
            Assert.Equal("42501", error.SqlState);
        }
        await f.AssertIntegrityAsync();
    }

    [PostgresFact]
    public async Task Duplicate_codes_foreign_keys_and_stale_versions_are_rejected()
    {
        await using var f = await PostgresFixture.CreateAsync();
        Assert.Equal(HttpStatusCode.Conflict, await f.StatusAsync("Administrator", "/api/v1/products", new ProductInput(null, null, "DEMO-RAW", "Duplicate", "unit", 0)));
        var data = new ProductInput(null, 1, "UPDATED", "Synthetic changed name", "unit", 0);
        var first = await f.SendAsync<ProductInput, EntityResult>("Administrator", $"/api/v1/products/{f.Raw}", data, method: HttpMethod.Put);
        Assert.Equal(2, first.Version);
        Assert.Equal(HttpStatusCode.Conflict, await f.StatusAsync("Administrator", $"/api/v1/products/{f.Raw}", data, method: HttpMethod.Put));
        var requestId = Guid.NewGuid(); var update = data with { ExpectedVersion = 1, Code = "ROUTE-CONTEXT" };
        await f.SendAsync<ProductInput, EntityResult>("Administrator", $"/api/v1/products/{f.Finished}", update, requestId, HttpMethod.Put);
        Assert.Equal(HttpStatusCode.Conflict, await f.StatusAsync("Administrator", $"/api/v1/products/{f.Raw}", update, requestId, HttpMethod.Put));
        var badProduct = Guid.NewGuid();
        var error = await Assert.ThrowsAsync<PostgresException>(() => f.Admin.Database.ExecuteSqlInterpolatedAsync($"INSERT INTO erp.stock_balances(product_id,warehouse_id,quantity,inventory_value,version) VALUES ({badProduct},{f.A},0,0,1)"));
        Assert.Equal("23503", error.SqlState);
    }

    [PostgresFact]
    public async Task Lost_database_connection_rolls_back_an_already_flushed_business_command()
    {
        await using var f = await PostgresFixture.CreateAsync(); await f.OpenStockAsync(f.Raw, 10, 10);
        await using var scope = f.Scope("Warehouse Officer");
        var db = scope.ServiceProvider.GetRequiredService<ErpDbContext>();
        var executor = scope.ServiceProvider.GetRequiredService<CommandExecutor>();
        var inventory = scope.ServiceProvider.GetRequiredService<InventoryService>(); var requestId = Guid.NewGuid();
        var data = new MovementInput("Out", f.A, null, [new(f.Raw, 3)], "Synthetic connection interruption");
        await Assert.ThrowsAnyAsync<NpgsqlException>(() => executor.RunAsync("SyntheticConnectionInterruption", new Command<MovementInput>(requestId, data), [Capabilities.StockMove], async _ =>
        {
            var result = await inventory.ManualAsync(data, requestId, CancellationToken.None);
            var connection = (NpgsqlConnection)db.Database.GetDbConnection();
            await using var pidCommand = new NpgsqlCommand("SELECT pg_backend_pid()", connection, (NpgsqlTransaction)db.Database.CurrentTransaction!.GetDbTransaction());
            var pid = (int)(await pidCommand.ExecuteScalarAsync())!;
            await f.Admin.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_terminate_backend({pid})");
            await db.Database.ExecuteSqlRawAsync("SELECT 1");
            return result;
        }, CancellationToken.None));
        Assert.Equal(10, (await f.BalanceAsync(f.Raw)).Quantity);
        Assert.False(await f.Admin.Set<CommandRequest>().AnyAsync(x => x.RequestId == requestId));
        Assert.False(await f.Admin.Set<StockMovement>().AnyAsync(x => x.RequestId == requestId));
        await f.AssertIntegrityAsync();
    }

    [PostgresFact]
    public async Task Payroll_requires_reviewed_inputs_and_keeps_prior_calculation_snapshot()
    {
        await using var f = await PostgresFixture.CreateAsync(); var subject = f.Subject("Employee");
        var employee = await f.Admin.Set<Employee>().AsNoTracking().SingleAsync(x => x.UserId == subject);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, await f.StatusAsync("HR Officer", "/api/v1/payroll-drafts", new PayrollInput(employee.Id, employee.Version, "2026-11", 2000)));
        for (var day = new DateOnly(2026, 11, 1); day.Month == 11; day = day.AddDays(1))
            if (day.DayOfWeek is not DayOfWeek.Saturday and not DayOfWeek.Sunday)
                await f.SendAsync<TimeInput, EntityResult>("HR Officer", "/api/v1/time-entries", new(null, null, employee.Id, day, "Normal", 8, 0, true));
        var overtime = await f.SendAsync<TimeInput, EntityResult>("HR Officer", "/api/v1/time-entries", new(null, null, employee.Id, new(2026, 11, 16), "Overtime", 2, 100, true));
        var first = await f.SendAsync<PayrollInput, PayrollResult>("HR Officer", "/api/v1/payroll-drafts", new(employee.Id, employee.Version, "2026-11", 2000));
        Assert.Equal(30200, first.Gross); Assert.Equal(28200, first.Net); Assert.Equal(1, first.Revision);
        await f.SendAsync<TimeInput, EntityResult>("HR Officer", "/api/v1/time-entries", new(overtime.Id, overtime.Version, employee.Id, new(2026, 11, 16), "Overtime", 3, 100, true));
        var second = await f.SendAsync<PayrollInput, PayrollResult>("HR Officer", "/api/v1/payroll-drafts", new(employee.Id, employee.Version, "2026-11", 2000));
        Assert.Equal(30300, second.Gross); Assert.Equal(2, second.Revision);
        var preserved = await f.Admin.Set<PayrollDraft>().AsNoTracking().SingleAsync(x => x.Id == first.Id); Assert.Equal(200, preserved.Overtime);
    }
}
