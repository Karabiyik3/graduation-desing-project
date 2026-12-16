using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Erp.Api.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class CreditNotes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "credit_notes",
                schema: "erp",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    number = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    invoice_id = table.Column<Guid>(type: "uuid", nullable: false),
                    partner_id = table.Column<Guid>(type: "uuid", nullable: false),
                    reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    net = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    tax = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    total = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    journal_id = table.Column<Guid>(type: "uuid", nullable: false),
                    movement_id = table.Column<Guid>(type: "uuid", nullable: true),
                    warehouse_id = table.Column<Guid>(type: "uuid", nullable: true),
                    request_id = table.Column<Guid>(type: "uuid", nullable: false),
                    version = table.Column<long>(type: "bigint", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_credit_notes", x => x.id);
                    table.CheckConstraint("ck_credit_notes_values", "total > 0 AND net >= 0 AND tax >= 0");
                    table.ForeignKey(
                        name: "FK_credit_notes_app_users_created_by",
                        column: x => x.created_by,
                        principalSchema: "erp",
                        principalTable: "app_users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_credit_notes_business_partners_partner_id",
                        column: x => x.partner_id,
                        principalSchema: "erp",
                        principalTable: "business_partners",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_credit_notes_invoices_invoice_id",
                        column: x => x.invoice_id,
                        principalSchema: "erp",
                        principalTable: "invoices",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_credit_notes_journal_entries_journal_id",
                        column: x => x.journal_id,
                        principalSchema: "erp",
                        principalTable: "journal_entries",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_credit_notes_stock_movements_movement_id",
                        column: x => x.movement_id,
                        principalSchema: "erp",
                        principalTable: "stock_movements",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "credit_note_lines",
                schema: "erp",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    credit_note_id = table.Column<Guid>(type: "uuid", nullable: false),
                    product_id = table.Column<Guid>(type: "uuid", nullable: false),
                    quantity = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    unit_price = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    demo_tax_rate = table.Column<decimal>(type: "numeric(18,6)", precision: 18, scale: 6, nullable: false),
                    net = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    tax = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    unit_cost = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    version = table.Column<long>(type: "bigint", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_credit_note_lines", x => x.id);
                    table.CheckConstraint("ck_credit_note_lines_values", "quantity > 0 AND unit_price >= 0 AND demo_tax_rate BETWEEN 0 AND 1 AND net >= 0 AND tax >= 0 AND unit_cost >= 0");
                    table.ForeignKey(
                        name: "FK_credit_note_lines_app_users_created_by",
                        column: x => x.created_by,
                        principalSchema: "erp",
                        principalTable: "app_users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_credit_note_lines_credit_notes_credit_note_id",
                        column: x => x.credit_note_id,
                        principalSchema: "erp",
                        principalTable: "credit_notes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_credit_note_lines_products_product_id",
                        column: x => x.product_id,
                        principalSchema: "erp",
                        principalTable: "products",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_credit_note_lines_created_by",
                schema: "erp",
                table: "credit_note_lines",
                column: "created_by");

            migrationBuilder.CreateIndex(
                name: "IX_credit_note_lines_credit_note_id",
                schema: "erp",
                table: "credit_note_lines",
                column: "credit_note_id");

            migrationBuilder.CreateIndex(
                name: "IX_credit_note_lines_product_id",
                schema: "erp",
                table: "credit_note_lines",
                column: "product_id");

            migrationBuilder.CreateIndex(
                name: "IX_credit_notes_created_by",
                schema: "erp",
                table: "credit_notes",
                column: "created_by");

            migrationBuilder.CreateIndex(
                name: "IX_credit_notes_invoice_id",
                schema: "erp",
                table: "credit_notes",
                column: "invoice_id");

            migrationBuilder.CreateIndex(
                name: "IX_credit_notes_journal_id",
                schema: "erp",
                table: "credit_notes",
                column: "journal_id");

            migrationBuilder.CreateIndex(
                name: "IX_credit_notes_movement_id",
                schema: "erp",
                table: "credit_notes",
                column: "movement_id");

            migrationBuilder.CreateIndex(
                name: "IX_credit_notes_number",
                schema: "erp",
                table: "credit_notes",
                column: "number",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_credit_notes_partner_id",
                schema: "erp",
                table: "credit_notes",
                column: "partner_id");

            migrationBuilder.CreateIndex(
                name: "IX_credit_notes_request_id",
                schema: "erp",
                table: "credit_notes",
                column: "request_id",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "credit_note_lines",
                schema: "erp");

            migrationBuilder.DropTable(
                name: "credit_notes",
                schema: "erp");
        }
    }
}
