using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Erp.Api.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class CreditCancelHolidays : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_orders_values",
                schema: "erp",
                table: "orders");

            migrationBuilder.AddColumn<string>(
                name: "reject_reason",
                schema: "erp",
                table: "production_orders",
                type: "character varying(160)",
                maxLength: 160,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "cancel_reason",
                schema: "erp",
                table: "orders",
                type: "character varying(160)",
                maxLength: 160,
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "valid_until",
                schema: "erp",
                table: "orders",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "credit_limit",
                schema: "erp",
                table: "business_partners",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddCheckConstraint(
                name: "ck_orders_values",
                schema: "erp",
                table: "orders",
                sql: "kind IN ('Sales','Purchase') AND status IN ('Quote','Draft','Confirmed','PendingApproval','Approved','Rejected','Fulfilled','Cancelled') AND net >= 0 AND tax >= 0");

            migrationBuilder.AddCheckConstraint(
                name: "ck_business_partners_credit_limit",
                schema: "erp",
                table: "business_partners",
                sql: "credit_limit >= 0");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_orders_values",
                schema: "erp",
                table: "orders");

            migrationBuilder.DropCheckConstraint(
                name: "ck_business_partners_credit_limit",
                schema: "erp",
                table: "business_partners");

            migrationBuilder.DropColumn(
                name: "reject_reason",
                schema: "erp",
                table: "production_orders");

            migrationBuilder.DropColumn(
                name: "cancel_reason",
                schema: "erp",
                table: "orders");

            migrationBuilder.DropColumn(
                name: "valid_until",
                schema: "erp",
                table: "orders");

            migrationBuilder.DropColumn(
                name: "credit_limit",
                schema: "erp",
                table: "business_partners");

            migrationBuilder.AddCheckConstraint(
                name: "ck_orders_values",
                schema: "erp",
                table: "orders",
                sql: "kind IN ('Sales','Purchase') AND status IN ('Quote','Draft','Confirmed','PendingApproval','Approved','Rejected','Fulfilled') AND net >= 0 AND tax >= 0");
        }
    }
}
