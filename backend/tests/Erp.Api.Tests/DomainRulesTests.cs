using Microsoft.EntityFrameworkCore;
using Xunit;
using Erp.Api.Configuration;
using Erp.Api.Domain;
using Erp.Api.Identity;
using Erp.Api.Persistence;

namespace Erp.Api.Tests;

public sealed class DomainRulesTests
{
    [Theory]
    [InlineData("1.005", "1.01")]
    [InlineData("-1.005", "-1.01")]
    [InlineData("98.004", "98.00")]
    public void Posting_uses_decimal_rounding_away_from_zero(string input, string expected) => Assert.Equal(Parse(expected), Rules.Money(Parse(input)));

    [Fact]
    public void Full_stock_issue_preserves_last_cent_of_authoritative_value()
    {
        var first = Rules.IssueValue(1, 3, 1);
        var second = Rules.IssueValue(1, 2, 1 - first);
        var last = Rules.IssueValue(1, 1, 1 - first - second);
        Assert.Equal(1, first + second + last);
        Assert.Equal(.33m, first); Assert.Equal(.34m, second); Assert.Equal(.33m, last);
    }

    [Fact]
    public void Invoice_rounds_each_line_before_summing()
    {
        var line = Rules.LineTotal(3, 1.005m, .2m);
        Assert.Equal(3.02m, line.Net); Assert.Equal(.60m, line.Tax);
        Assert.Throws<DomainException>(() => Rules.LineTotal(1, 10, 1.01m));
    }

    [Theory]
    [InlineData("2026-11-16", "2026-11-20", 5)]
    [InlineData("2026-11-20", "2026-11-23", 2)]
    [InlineData("2026-10-26", "2026-10-30", 4)]
    [InlineData("2026-05-25", "2026-05-29", 2)]
    public void Leave_demo_counts_weekdays(string start, string end, int days) => Assert.Equal(days, Rules.WorkingDays(DateOnly.Parse(start), DateOnly.Parse(end)));

    [Theory]
    [InlineData("2026-11-21", "2026-11-22")]
    [InlineData("2026-10-29", "2026-10-29")]
    [InlineData("2026-12-31", "2027-01-01")]
    [InlineData("2026-11-20", "2026-11-16")]
    public void Leave_rejects_empty_reversed_or_cross_year_intervals(string start, string end) => Assert.Throws<DomainException>(() => Rules.WorkingDays(DateOnly.Parse(start), DateOnly.Parse(end)));

    [Fact]
    public void Manager_and_administrator_do_not_implicitly_gain_sensitive_capabilities()
    {
        Assert.DoesNotContain(Capabilities.Hr, Capabilities.RolePermissions["Administrator"]);
        Assert.DoesNotContain(Capabilities.FinanceRead, Capabilities.RolePermissions["Manager"]);
        Assert.DoesNotContain(Capabilities.OwnLeave, Capabilities.RolePermissions["HR Officer"]);
        Assert.DoesNotContain(Capabilities.Purchase, Capabilities.RolePermissions["Manager"]);
        Assert.DoesNotContain(Capabilities.EnergyRead, Capabilities.RolePermissions["Warehouse Officer"]);
        Assert.Equal(9, Capabilities.RolePermissions.Count);
    }

    [Fact]
    public void Model_has_only_the_58_erp_tables_with_private_schema_and_restricting_foreign_keys()
    {
        using var db = new ErpDbContext(new DbContextOptionsBuilder<ErpDbContext>().UseNpgsql().Options);
        var entities = db.Model.GetEntityTypes().ToArray();
        Assert.Equal(58, entities.Length); // +document_attachments (B15), +application_ai_scores (B20c), +7 operations tables (credit notes, work centers, inspections, purchase requests, budgets, attachments)
        Assert.All(entities, entity => Assert.Equal("erp", entity.GetSchema()));
        Assert.DoesNotContain(entities, entity => entity.GetTableName()!.Contains("knowledge", StringComparison.Ordinal));
        Assert.All(entities.SelectMany(x => x.GetForeignKeys()), key => Assert.Equal(DeleteBehavior.Restrict, key.DeleteBehavior));
        Assert.True(db.Model.FindEntityType(typeof(StockBalance))!.FindProperty("Version")!.IsConcurrencyToken);
        Assert.Equal(2, db.Model.FindEntityType(typeof(StockLine))!.FindProperty("SignedValue")!.GetScale());
        Assert.Equal(4, db.Model.FindEntityType(typeof(OrderLine))!.FindProperty("Quantity")!.GetScale());
        Assert.Equal(6, db.Model.FindEntityType(typeof(OrderLine))!.FindProperty("DemoTaxRate")!.GetScale());
        Assert.Equal("rate_litres_per100_km", db.Model.FindEntityType(typeof(TransportLeg))!.FindProperty("RateLitresPer100Km")!.GetColumnName());
    }

    [Fact]
    public void Runtime_connection_rejects_owner_account_and_nonlocal_unverified_tls()
    {
        Assert.Throws<DomainException>(() => ConnectionRules.ValidateRuntime("Host=127.0.0.1;Username=postgres;Password=example", true));
        Assert.Throws<DomainException>(() => ConnectionRules.ValidateRuntime("Host=db.example.invalid;Username=erp_runtime;Password=example;SSL Mode=Require", false));
        ConnectionRules.ValidateRuntime("Host=127.0.0.1;Username=erp_runtime;Password=example", true);
    }

    [Fact]
    public void Supabase_session_pooler_requires_runtime_role_for_the_auth_project()
    {
        const string issuer = "https://abcdefghijklmnopqrst.supabase.co/auth/v1";
        const string runtime = "Host=aws-1-ap-southeast-1.pooler.supabase.com;Port=5432;Username=erp_runtime.abcdefghijklmnopqrst;Password=example;SSL Mode=VerifyFull";
        ConnectionRules.ValidateRuntime(runtime, true, issuer);
        Assert.Throws<DomainException>(() => ConnectionRules.ValidateRuntime(runtime, true, "https://xxxxxxxxxxxxxxxxxxxx.supabase.co/auth/v1"));
        Assert.Throws<DomainException>(() => ConnectionRules.ValidateRuntime(runtime.Replace("erp_runtime.", "postgres."), true, issuer));
        Assert.Throws<DomainException>(() => ConnectionRules.ValidateRuntime(runtime.Replace("VerifyFull", "Require"), true, issuer));
    }

    [Fact]
    public void Jwt_configuration_pins_the_issuer_jwks_and_rejects_remote_shared_secret()
    {
        Assert.Throws<DomainException>(() => new AuthOptions { Issuer = "https://auth.example.invalid/auth/v1", JwksUrl = "https://attacker.invalid/keys" }.Validate(false));
        Assert.Throws<DomainException>(() => new AuthOptions { Issuer = "https://auth.example.invalid/auth/v1", SigningSecret = new string('x', 64) }.Validate(false));
        new AuthOptions { Issuer = "https://auth.example.invalid/auth/v1", JwksUrl = "https://auth.example.invalid/auth/v1/.well-known/jwks.json" }.Validate(false);
    }

    private static decimal Parse(string value) => decimal.Parse(value, System.Globalization.CultureInfo.InvariantCulture);
}
