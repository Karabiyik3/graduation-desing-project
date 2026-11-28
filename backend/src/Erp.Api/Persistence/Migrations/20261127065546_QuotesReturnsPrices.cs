using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Erp.Api.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class QuotesReturnsPrices : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_products_values",
                schema: "erp",
                table: "products");

            migrationBuilder.DropCheckConstraint(
                name: "ck_orders_values",
                schema: "erp",
                table: "orders");

            migrationBuilder.AddColumn<decimal>(
                name: "sale_price",
                schema: "erp",
                table: "products",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.CreateTable(
                name: "order_returns",
                schema: "erp",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    order_id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    receipt_id = table.Column<Guid>(type: "uuid", nullable: true),
                    warehouse_id = table.Column<Guid>(type: "uuid", nullable: false),
                    movement_id = table.Column<Guid>(type: "uuid", nullable: false),
                    journal_id = table.Column<Guid>(type: "uuid", nullable: false),
                    request_id = table.Column<Guid>(type: "uuid", nullable: false),
                    reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    version = table.Column<long>(type: "bigint", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_order_returns", x => x.id);
                    table.CheckConstraint("ck_order_returns_values", "kind IN ('Sales','Purchase') AND (kind = 'Purchase') = (receipt_id IS NOT NULL)");
                    table.ForeignKey(
                        name: "FK_order_returns_app_users_created_by",
                        column: x => x.created_by,
                        principalSchema: "erp",
                        principalTable: "app_users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_order_returns_journal_entries_journal_id",
                        column: x => x.journal_id,
                        principalSchema: "erp",
                        principalTable: "journal_entries",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_order_returns_orders_order_id",
                        column: x => x.order_id,
                        principalSchema: "erp",
                        principalTable: "orders",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_order_returns_receipts_receipt_id",
                        column: x => x.receipt_id,
                        principalSchema: "erp",
                        principalTable: "receipts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_order_returns_stock_movements_movement_id",
                        column: x => x.movement_id,
                        principalSchema: "erp",
                        principalTable: "stock_movements",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_order_returns_warehouses_warehouse_id",
                        column: x => x.warehouse_id,
                        principalSchema: "erp",
                        principalTable: "warehouses",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "order_return_lines",
                schema: "erp",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    return_id = table.Column<Guid>(type: "uuid", nullable: false),
                    order_line_id = table.Column<Guid>(type: "uuid", nullable: false),
                    receipt_id = table.Column<Guid>(type: "uuid", nullable: true),
                    quantity = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    unit_cost = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    version = table.Column<long>(type: "bigint", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_order_return_lines", x => x.id);
                    table.CheckConstraint("ck_order_return_lines_values", "quantity > 0 AND unit_cost >= 0");
                    table.ForeignKey(
                        name: "FK_order_return_lines_app_users_created_by",
                        column: x => x.created_by,
                        principalSchema: "erp",
                        principalTable: "app_users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_order_return_lines_order_lines_order_line_id",
                        column: x => x.order_line_id,
                        principalSchema: "erp",
                        principalTable: "order_lines",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_order_return_lines_order_returns_return_id",
                        column: x => x.return_id,
                        principalSchema: "erp",
                        principalTable: "order_returns",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_order_return_lines_receipts_receipt_id",
                        column: x => x.receipt_id,
                        principalSchema: "erp",
                        principalTable: "receipts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.AddCheckConstraint(
                name: "ck_products_values",
                schema: "erp",
                table: "products",
                sql: "reorder_level >= 0 AND sale_price >= 0");

            migrationBuilder.AddCheckConstraint(
                name: "ck_orders_values",
                schema: "erp",
                table: "orders",
                sql: "kind IN ('Sales','Purchase') AND status IN ('Quote','Draft','Confirmed','PendingApproval','Approved','Rejected','Fulfilled') AND net >= 0 AND tax >= 0");

            migrationBuilder.CreateIndex(
                name: "IX_order_return_lines_created_by",
                schema: "erp",
                table: "order_return_lines",
                column: "created_by");

            migrationBuilder.CreateIndex(
                name: "IX_order_return_lines_order_line_id",
                schema: "erp",
                table: "order_return_lines",
                column: "order_line_id");

            migrationBuilder.CreateIndex(
                name: "IX_order_return_lines_receipt_id",
                schema: "erp",
                table: "order_return_lines",
                column: "receipt_id");

            migrationBuilder.CreateIndex(
                name: "IX_order_return_lines_return_id",
                schema: "erp",
                table: "order_return_lines",
                column: "return_id");

            migrationBuilder.CreateIndex(
                name: "IX_order_returns_created_by",
                schema: "erp",
                table: "order_returns",
                column: "created_by");

            migrationBuilder.CreateIndex(
                name: "IX_order_returns_journal_id",
                schema: "erp",
                table: "order_returns",
                column: "journal_id");

            migrationBuilder.CreateIndex(
                name: "IX_order_returns_movement_id",
                schema: "erp",
                table: "order_returns",
                column: "movement_id");

            migrationBuilder.CreateIndex(
                name: "IX_order_returns_order_id",
                schema: "erp",
                table: "order_returns",
                column: "order_id");

            migrationBuilder.CreateIndex(
                name: "IX_order_returns_receipt_id",
                schema: "erp",
                table: "order_returns",
                column: "receipt_id");

            migrationBuilder.CreateIndex(
                name: "IX_order_returns_request_id",
                schema: "erp",
                table: "order_returns",
                column: "request_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_order_returns_warehouse_id",
                schema: "erp",
                table: "order_returns",
                column: "warehouse_id");
        
            // Same ledger protection as the initial schema: posted returns are corrected, never edited.
            foreach (var table in new[] { "order_returns", "order_return_lines" })
                migrationBuilder.Sql($"CREATE TRIGGER protect_posted_record BEFORE UPDATE OR DELETE ON erp.\"{table}\" FOR EACH ROW EXECUTE FUNCTION erp.reject_posted_change()");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "order_return_lines",
                schema: "erp");

            migrationBuilder.DropTable(
                name: "order_returns",
                schema: "erp");

            migrationBuilder.DropCheckConstraint(
                name: "ck_products_values",
                schema: "erp",
                table: "products");

            migrationBuilder.DropCheckConstraint(
                name: "ck_orders_values",
                schema: "erp",
                table: "orders");

            migrationBuilder.DropColumn(
                name: "sale_price",
                schema: "erp",
                table: "products");

            migrationBuilder.AddCheckConstraint(
                name: "ck_products_values",
                schema: "erp",
                table: "products",
                sql: "reorder_level >= 0");

            migrationBuilder.AddCheckConstraint(
                name: "ck_orders_values",
                schema: "erp",
                table: "orders",
                sql: "kind IN ('Sales','Purchase') AND status IN ('Draft','Confirmed','PendingApproval','Approved','Rejected','Fulfilled') AND net >= 0 AND tax >= 0");
        }
    }
}
