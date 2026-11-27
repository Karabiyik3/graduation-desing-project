using Microsoft.EntityFrameworkCore;
using Erp.Api.Domain;
using Erp.Api.Persistence;
using Erp.Contracts.Erp;

namespace Erp.Api.Modules;

public sealed class ReferenceService(ErpDbContext db)
{
    public async Task<EntityResult> ProductAsync(ProductInput input, CancellationToken ct)
    {
        Rules.Nonnegative(input.ReorderLevel);
        var product = input.Id is null ? new Product() : Rules.Found(await db.Set<Product>().FindAsync([input.Id.Value], ct));
        if (input.Id is not null)
        {
            Rules.Version(product.Version, input.ExpectedVersion);
            if (product.Unit != input.Unit)
                Rules.Require(!await db.Set<StockLine>().AnyAsync(x => x.ProductId == product.Id, ct), "unit_in_use", "A product's base unit cannot change after a stock posting.", 409);
        }
        product.Code = Rules.Text(input.Code, 40); product.Name = Rules.Text(input.Name); product.Unit = Rules.Text(input.Unit, 20);
        product.ReorderLevel = input.ReorderLevel; product.Active = input.Active;
        Rules.Nonnegative(input.SalePrice); Rules.Precision(input.SalePrice, 2); product.SalePrice = input.SalePrice;
        if (input.Id is null) db.Add(product);
        await db.SaveChangesAsync(ct);
        return new(product.Id, product.Version);
    }

    public async Task<EntityResult> WarehouseAsync(WarehouseInput input, CancellationToken ct)
    {
        var warehouse = input.Id is null ? new Warehouse() : Rules.Found(await db.Set<Warehouse>().FindAsync([input.Id.Value], ct));
        if (input.Id is not null) Rules.Version(warehouse.Version, input.ExpectedVersion);
        warehouse.Code = Rules.Text(input.Code, 40); warehouse.Name = Rules.Text(input.Name); warehouse.Active = input.Active; warehouse.City = Rules.OptionalText(input.City, 80);
        if (input.Id is null) db.Add(warehouse);
        await db.SaveChangesAsync(ct);
        return new(warehouse.Id, warehouse.Version);
    }

    public async Task<EntityResult> PartnerAsync(PartnerInput input, CancellationToken ct)
    {
        Rules.Require(input.Kind is "Customer" or "Supplier", "invalid_partner_kind", "Choose Customer or Supplier.");
        Rules.Require(input.Contact is not null && input.Contact.Length <= 1000, "invalid_contact", "Use a synthetic contact of at most 1000 characters.");
        var partner = input.Id is null ? new Partner() : Rules.Found(await db.Set<Partner>().FindAsync([input.Id.Value], ct));
        if (input.Id is not null)
        {
            Rules.Version(partner.Version, input.ExpectedVersion);
            Rules.Require(partner.Kind == input.Kind, "partner_kind_immutable", "A partner's kind cannot change.", 409);
        }
        partner.Code = Rules.Text(input.Code, 40); partner.Kind = input.Kind; partner.Name = Rules.Text(input.Name);
        partner.Contact = System.Text.Json.JsonSerializer.Serialize(new { syntheticContact = input.Contact }); partner.Active = input.Active;
        Rules.Require(input.PaymentTermDays is >= 0 and <= 365, "invalid_payment_term", "Payment terms must be 0 to 365 days.");
        partner.TaxNumber = Rules.OptionalText(input.TaxNumber, 20); partner.City = Rules.OptionalText(input.City, 80); partner.PaymentTermDays = input.PaymentTermDays;
        if (input.Id is null) db.Add(partner);
        await db.SaveChangesAsync(ct);
        return new(partner.Id, partner.Version);
    }
}
