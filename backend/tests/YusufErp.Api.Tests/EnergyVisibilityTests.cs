using Xunit;
using YusufErp.Api.Platform;

namespace YusufErp.Api.Tests;

public sealed class EnergyVisibilityTests
{
    private const string Batch = """{"scope":{"productionOrderIds":["a"],"warehouseIds":[],"legIds":[]}}""";
    private const string Warehouse = """{"scope":{"productionOrderIds":[],"warehouseIds":["b"],"legIds":[]}}""";
    private const string Mixed = """{"scope":{"productionOrderIds":["a"],"warehouseIds":[],"legIds":["c"]}}""";

    [Theory]
    [InlineData(Batch, new[] { "energy.batch" }, true)]
    [InlineData(Batch, new[] { "energy.warehouse" }, false)]
    [InlineData(Warehouse, new[] { "energy.warehouse" }, true)]
    [InlineData(Warehouse, new[] { "energy.batch" }, false)]
    [InlineData(Mixed, new[] { "energy.batch" }, false)]
    [InlineData(Mixed, new[] { "energy.batch", "energy.warehouse" }, true)]
    [InlineData(Mixed, new[] { "energy.read" }, true)]
    public void Source_list_uses_the_same_scope_rule_as_source_detail(string metadata, string[] permissions, bool visible) =>
        Assert.Equal(visible, ErpEndpoints.CanReadEnergySource(metadata, permissions));
}
