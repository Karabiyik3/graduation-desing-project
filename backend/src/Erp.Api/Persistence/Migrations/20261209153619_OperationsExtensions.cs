using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Erp.Api.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class OperationsExtensions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "lot",
                schema: "erp",
                table: "receipt_lines",
                type: "character varying(160)",
                maxLength: 160,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "bin_location",
                schema: "erp",
                table: "products",
                type: "character varying(160)",
                maxLength: 160,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "purchase_factor",
                schema: "erp",
                table: "products",
                type: "numeric(18,4)",
                precision: 18,
                scale: 4,
                nullable: false,
                defaultValue: 1m);

            migrationBuilder.AddColumn<string>(
                name: "purchase_unit",
                schema: "erp",
                table: "products",
                type: "character varying(160)",
                maxLength: 160,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "planned_hours",
                schema: "erp",
                table: "production_orders",
                type: "numeric(18,4)",
                precision: 18,
                scale: 4,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<DateOnly>(
                name: "planned_start",
                schema: "erp",
                table: "production_orders",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "work_center_id",
                schema: "erp",
                table: "production_orders",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "currency",
                schema: "erp",
                table: "orders",
                type: "character varying(160)",
                maxLength: 160,
                nullable: false,
                defaultValue: "TRY");

            migrationBuilder.AddColumn<decimal>(
                name: "exchange_rate",
                schema: "erp",
                table: "orders",
                type: "numeric(18,4)",
                precision: 18,
                scale: 4,
                nullable: false,
                defaultValue: 1m);

            migrationBuilder.AddColumn<string>(
                name: "cost_center",
                schema: "erp",
                table: "journal_lines",
                type: "character varying(160)",
                maxLength: 160,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "lot",
                schema: "erp",
                table: "delivery_lines",
                type: "character varying(160)",
                maxLength: 160,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "discount_rate",
                schema: "erp",
                table: "business_partners",
                type: "numeric(18,4)",
                precision: 18,
                scale: 4,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.CreateTable(
                name: "attachments",
                schema: "erp",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    target_type = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    target_id = table.Column<Guid>(type: "uuid", nullable: false),
                    file_name = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    content_type = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    file_size = table.Column<int>(type: "integer", nullable: false),
                    content = table.Column<byte[]>(type: "bytea", nullable: false),
                    active = table.Column<bool>(type: "boolean", nullable: false),
                    version = table.Column<long>(type: "bigint", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_attachments", x => x.id);
                    table.CheckConstraint("ck_attachments_values", "target_type IN ('Invoice','Order','Employee') AND file_size BETWEEN 1 AND 2097152");
                    table.ForeignKey(
                        name: "FK_attachments_app_users_created_by",
                        column: x => x.created_by,
                        principalSchema: "erp",
                        principalTable: "app_users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "budgets",
                schema: "erp",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    account_id = table.Column<Guid>(type: "uuid", nullable: false),
                    period = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    version = table.Column<long>(type: "bigint", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_budgets", x => x.id);
                    table.CheckConstraint("ck_budgets_values", "amount >= 0 AND period ~ '^[0-9]{4}-(0[1-9]|1[0-2])$'");
                    table.ForeignKey(
                        name: "FK_budgets_accounts_account_id",
                        column: x => x.account_id,
                        principalSchema: "erp",
                        principalTable: "accounts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_budgets_app_users_created_by",
                        column: x => x.created_by,
                        principalSchema: "erp",
                        principalTable: "app_users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "purchase_requests",
                schema: "erp",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    number = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    product_id = table.Column<Guid>(type: "uuid", nullable: false),
                    quantity = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    status = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    order_id = table.Column<Guid>(type: "uuid", nullable: true),
                    decision_note = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    version = table.Column<long>(type: "bigint", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_purchase_requests", x => x.id);
                    table.CheckConstraint("ck_purchase_requests_values", "quantity > 0 AND status IN ('Open','Ordered','Rejected')");
                    table.ForeignKey(
                        name: "FK_purchase_requests_app_users_created_by",
                        column: x => x.created_by,
                        principalSchema: "erp",
                        principalTable: "app_users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_purchase_requests_orders_order_id",
                        column: x => x.order_id,
                        principalSchema: "erp",
                        principalTable: "orders",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_purchase_requests_products_product_id",
                        column: x => x.product_id,
                        principalSchema: "erp",
                        principalTable: "products",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "quality_inspections",
                schema: "erp",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    production_order_id = table.Column<Guid>(type: "uuid", nullable: true),
                    receipt_id = table.Column<Guid>(type: "uuid", nullable: true),
                    result = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    note = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    version = table.Column<long>(type: "bigint", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_quality_inspections", x => x.id);
                    table.CheckConstraint("ck_quality_inspections_values", "result IN ('Passed','Failed') AND ((production_order_id IS NULL) <> (receipt_id IS NULL))");
                    table.ForeignKey(
                        name: "FK_quality_inspections_app_users_created_by",
                        column: x => x.created_by,
                        principalSchema: "erp",
                        principalTable: "app_users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_quality_inspections_production_orders_production_order_id",
                        column: x => x.production_order_id,
                        principalSchema: "erp",
                        principalTable: "production_orders",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_quality_inspections_receipts_receipt_id",
                        column: x => x.receipt_id,
                        principalSchema: "erp",
                        principalTable: "receipts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "work_centers",
                schema: "erp",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    code = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    name = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    hours_per_day = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    active = table.Column<bool>(type: "boolean", nullable: false),
                    version = table.Column<long>(type: "bigint", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_work_centers", x => x.id);
                    table.CheckConstraint("ck_work_centers_hours", "hours_per_day > 0 AND hours_per_day <= 24");
                    table.ForeignKey(
                        name: "FK_work_centers_app_users_created_by",
                        column: x => x.created_by,
                        principalSchema: "erp",
                        principalTable: "app_users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.AddCheckConstraint(
                name: "ck_products_purchase_factor",
                schema: "erp",
                table: "products",
                sql: "purchase_factor > 0");

            migrationBuilder.CreateIndex(
                name: "IX_production_orders_work_center_id",
                schema: "erp",
                table: "production_orders",
                column: "work_center_id");

            migrationBuilder.AddCheckConstraint(
                name: "ck_production_orders_planned_hours",
                schema: "erp",
                table: "production_orders",
                sql: "planned_hours >= 0");

            migrationBuilder.AddCheckConstraint(
                name: "ck_orders_currency",
                schema: "erp",
                table: "orders",
                sql: "currency IN ('TRY','USD','EUR','GBP') AND exchange_rate > 0 AND (currency <> 'TRY' OR exchange_rate = 1)");

            migrationBuilder.AddCheckConstraint(
                name: "ck_business_partners_discount",
                schema: "erp",
                table: "business_partners",
                sql: "discount_rate BETWEEN 0 AND 0.5");

            migrationBuilder.CreateIndex(
                name: "IX_attachments_created_by",
                schema: "erp",
                table: "attachments",
                column: "created_by");

            migrationBuilder.CreateIndex(
                name: "IX_attachments_target_type_target_id",
                schema: "erp",
                table: "attachments",
                columns: new[] { "target_type", "target_id" });

            migrationBuilder.CreateIndex(
                name: "IX_budgets_account_id_period",
                schema: "erp",
                table: "budgets",
                columns: new[] { "account_id", "period" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_budgets_created_by",
                schema: "erp",
                table: "budgets",
                column: "created_by");

            migrationBuilder.CreateIndex(
                name: "IX_purchase_requests_created_by",
                schema: "erp",
                table: "purchase_requests",
                column: "created_by");

            migrationBuilder.CreateIndex(
                name: "IX_purchase_requests_number",
                schema: "erp",
                table: "purchase_requests",
                column: "number",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_purchase_requests_order_id",
                schema: "erp",
                table: "purchase_requests",
                column: "order_id");

            migrationBuilder.CreateIndex(
                name: "IX_purchase_requests_product_id",
                schema: "erp",
                table: "purchase_requests",
                column: "product_id");

            migrationBuilder.CreateIndex(
                name: "IX_purchase_requests_status",
                schema: "erp",
                table: "purchase_requests",
                column: "status");

            migrationBuilder.CreateIndex(
                name: "IX_quality_inspections_created_by",
                schema: "erp",
                table: "quality_inspections",
                column: "created_by");

            migrationBuilder.CreateIndex(
                name: "IX_quality_inspections_production_order_id",
                schema: "erp",
                table: "quality_inspections",
                column: "production_order_id");

            migrationBuilder.CreateIndex(
                name: "IX_quality_inspections_receipt_id",
                schema: "erp",
                table: "quality_inspections",
                column: "receipt_id");

            migrationBuilder.CreateIndex(
                name: "IX_work_centers_code",
                schema: "erp",
                table: "work_centers",
                column: "code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_work_centers_created_by",
                schema: "erp",
                table: "work_centers",
                column: "created_by");

            migrationBuilder.AddForeignKey(
                name: "FK_production_orders_work_centers_work_center_id",
                schema: "erp",
                table: "production_orders",
                column: "work_center_id",
                principalSchema: "erp",
                principalTable: "work_centers",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);
            foreach (var table in new[] { "quality_inspections", "credit_notes", "credit_note_lines" })
                migrationBuilder.Sql($"CREATE TRIGGER protect_posted_record BEFORE UPDATE OR DELETE ON erp.\"{table}\" FOR EACH ROW EXECUTE FUNCTION erp.reject_posted_change()");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            foreach (var table in new[] { "quality_inspections", "credit_notes", "credit_note_lines" })
                migrationBuilder.Sql($"DROP TRIGGER IF EXISTS protect_posted_record ON erp.\"{table}\"");

            migrationBuilder.DropForeignKey(
                name: "FK_production_orders_work_centers_work_center_id",
                schema: "erp",
                table: "production_orders");

            migrationBuilder.DropTable(
                name: "attachments",
                schema: "erp");

            migrationBuilder.DropTable(
                name: "budgets",
                schema: "erp");

            migrationBuilder.DropTable(
                name: "purchase_requests",
                schema: "erp");

            migrationBuilder.DropTable(
                name: "quality_inspections",
                schema: "erp");

            migrationBuilder.DropTable(
                name: "work_centers",
                schema: "erp");

            migrationBuilder.DropCheckConstraint(
                name: "ck_products_purchase_factor",
                schema: "erp",
                table: "products");

            migrationBuilder.DropIndex(
                name: "IX_production_orders_work_center_id",
                schema: "erp",
                table: "production_orders");

            migrationBuilder.DropCheckConstraint(
                name: "ck_production_orders_planned_hours",
                schema: "erp",
                table: "production_orders");

            migrationBuilder.DropCheckConstraint(
                name: "ck_orders_currency",
                schema: "erp",
                table: "orders");

            migrationBuilder.DropCheckConstraint(
                name: "ck_business_partners_discount",
                schema: "erp",
                table: "business_partners");

            migrationBuilder.DropColumn(
                name: "lot",
                schema: "erp",
                table: "receipt_lines");

            migrationBuilder.DropColumn(
                name: "bin_location",
                schema: "erp",
                table: "products");

            migrationBuilder.DropColumn(
                name: "purchase_factor",
                schema: "erp",
                table: "products");

            migrationBuilder.DropColumn(
                name: "purchase_unit",
                schema: "erp",
                table: "products");

            migrationBuilder.DropColumn(
                name: "planned_hours",
                schema: "erp",
                table: "production_orders");

            migrationBuilder.DropColumn(
                name: "planned_start",
                schema: "erp",
                table: "production_orders");

            migrationBuilder.DropColumn(
                name: "work_center_id",
                schema: "erp",
                table: "production_orders");

            migrationBuilder.DropColumn(
                name: "currency",
                schema: "erp",
                table: "orders");

            migrationBuilder.DropColumn(
                name: "exchange_rate",
                schema: "erp",
                table: "orders");

            migrationBuilder.DropColumn(
                name: "cost_center",
                schema: "erp",
                table: "journal_lines");

            migrationBuilder.DropColumn(
                name: "lot",
                schema: "erp",
                table: "delivery_lines");

            migrationBuilder.DropColumn(
                name: "discount_rate",
                schema: "erp",
                table: "business_partners");
        }
    }
}
