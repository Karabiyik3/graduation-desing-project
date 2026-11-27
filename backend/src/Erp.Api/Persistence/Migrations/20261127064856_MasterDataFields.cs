using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Erp.Api.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class MasterDataFields : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "city",
                schema: "erp",
                table: "warehouses",
                type: "character varying(160)",
                maxLength: 160,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "note",
                schema: "erp",
                table: "orders",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "warehouse_id",
                schema: "erp",
                table: "orders",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "due_date",
                schema: "erp",
                table: "invoices",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "department",
                schema: "erp",
                table: "employees",
                type: "character varying(160)",
                maxLength: 160,
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "hire_date",
                schema: "erp",
                table: "employees",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "title",
                schema: "erp",
                table: "employees",
                type: "character varying(160)",
                maxLength: 160,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "city",
                schema: "erp",
                table: "business_partners",
                type: "character varying(160)",
                maxLength: 160,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "payment_term_days",
                schema: "erp",
                table: "business_partners",
                type: "integer",
                nullable: false,
                defaultValue: 30);

            migrationBuilder.AddColumn<string>(
                name: "tax_number",
                schema: "erp",
                table: "business_partners",
                type: "character varying(160)",
                maxLength: 160,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_orders_warehouse_id",
                schema: "erp",
                table: "orders",
                column: "warehouse_id");

            migrationBuilder.AddCheckConstraint(
                name: "ck_business_partners_payment_term",
                schema: "erp",
                table: "business_partners",
                sql: "payment_term_days BETWEEN 0 AND 365");

            migrationBuilder.AddForeignKey(
                name: "FK_orders_warehouses_warehouse_id",
                schema: "erp",
                table: "orders",
                column: "warehouse_id",
                principalSchema: "erp",
                principalTable: "warehouses",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_orders_warehouses_warehouse_id",
                schema: "erp",
                table: "orders");

            migrationBuilder.DropIndex(
                name: "IX_orders_warehouse_id",
                schema: "erp",
                table: "orders");

            migrationBuilder.DropCheckConstraint(
                name: "ck_business_partners_payment_term",
                schema: "erp",
                table: "business_partners");

            migrationBuilder.DropColumn(
                name: "city",
                schema: "erp",
                table: "warehouses");

            migrationBuilder.DropColumn(
                name: "note",
                schema: "erp",
                table: "orders");

            migrationBuilder.DropColumn(
                name: "warehouse_id",
                schema: "erp",
                table: "orders");

            migrationBuilder.DropColumn(
                name: "due_date",
                schema: "erp",
                table: "invoices");

            migrationBuilder.DropColumn(
                name: "department",
                schema: "erp",
                table: "employees");

            migrationBuilder.DropColumn(
                name: "hire_date",
                schema: "erp",
                table: "employees");

            migrationBuilder.DropColumn(
                name: "title",
                schema: "erp",
                table: "employees");

            migrationBuilder.DropColumn(
                name: "city",
                schema: "erp",
                table: "business_partners");

            migrationBuilder.DropColumn(
                name: "payment_term_days",
                schema: "erp",
                table: "business_partners");

            migrationBuilder.DropColumn(
                name: "tax_number",
                schema: "erp",
                table: "business_partners");
        }
    }
}
