namespace Erp.Api.Identity;

public static class Capabilities
{
    public const string Users = "users.manage", Master = "inventory.master", StockRead = "inventory.read", StockMove = "inventory.move",
        Sales = "commerce.sales", Purchase = "commerce.purchase", PurchaseDraft = "commerce.purchase-draft", Approve = "commerce.approve",
        Deliver = "commerce.deliver", Receive = "commerce.receive", CommercialSummary = "commerce.summary", Finance = "finance.post",
        FinanceRead = "finance.detail", FinanceSummary = "finance.summary", Production = "production.manage", ProductionRead = "production.detail",
        ProductionSummary = "production.summary", Hr = "hr.manage", OwnLeave = "hr.own", EnergyWarehouse = "energy.warehouse",
        EnergyBatch = "energy.batch", EnergyRead = "energy.read", Audit = "audit.read", Recruit = "hr.recruit";

    public static readonly IReadOnlyDictionary<string, string[]> RolePermissions = new Dictionary<string, string[]>
    {
        ["Administrator"] = [Users, Master, Audit],
        ["Manager"] = [StockRead, CommercialSummary, PurchaseDraft, Approve, FinanceSummary, ProductionSummary, EnergyRead, Audit],
        ["Sales Officer"] = [StockRead, Sales, Deliver],
        ["Purchasing Officer"] = [StockRead, Purchase, PurchaseDraft],
        ["Warehouse Officer"] = [Master, StockRead, StockMove, Receive, Deliver, EnergyWarehouse],
        ["Accountant"] = [Finance, FinanceRead],
        ["Production Planner"] = [StockRead, Production, ProductionRead, EnergyBatch],
        ["HR Officer"] = [Hr, Recruit],
        ["Employee"] = [OwnLeave]
    };
}
