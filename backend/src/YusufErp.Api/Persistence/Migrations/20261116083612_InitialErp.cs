using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace YusufErp.Api.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class InitialErp : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "erp");

            migrationBuilder.CreateTable(
                name: "app_users",
                schema: "erp",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    display_name = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    active = table.Column<bool>(type: "boolean", nullable: false),
                    version = table.Column<long>(type: "bigint", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_app_users", x => x.id);
                    table.ForeignKey(
                        name: "FK_app_users_app_users_created_by",
                        column: x => x.created_by,
                        principalSchema: "erp",
                        principalTable: "app_users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "accounts",
                schema: "erp",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    code = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    name = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    kind = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    active = table.Column<bool>(type: "boolean", nullable: false),
                    version = table.Column<long>(type: "bigint", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_accounts", x => x.id);
                    table.ForeignKey(
                        name: "FK_accounts_app_users_created_by",
                        column: x => x.created_by,
                        principalSchema: "erp",
                        principalTable: "app_users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "audit_events",
                schema: "erp",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: true),
                    operation = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    target_type = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    target_id = table.Column<Guid>(type: "uuid", nullable: true),
                    request_id = table.Column<Guid>(type: "uuid", nullable: true),
                    outcome = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    occurred_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    redacted_metadata = table.Column<string>(type: "jsonb", nullable: false),
                    version = table.Column<long>(type: "bigint", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_audit_events", x => x.id);
                    table.ForeignKey(
                        name: "FK_audit_events_app_users_actor_id",
                        column: x => x.actor_id,
                        principalSchema: "erp",
                        principalTable: "app_users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_audit_events_app_users_created_by",
                        column: x => x.created_by,
                        principalSchema: "erp",
                        principalTable: "app_users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "business_partners",
                schema: "erp",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    code = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    kind = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    name = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    contact = table.Column<string>(type: "jsonb", nullable: false),
                    active = table.Column<bool>(type: "boolean", nullable: false),
                    version = table.Column<long>(type: "bigint", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_business_partners", x => x.id);
                    table.CheckConstraint("ck_business_partners_values", "kind IN ('Customer','Supplier')");
                    table.ForeignKey(
                        name: "FK_business_partners_app_users_created_by",
                        column: x => x.created_by,
                        principalSchema: "erp",
                        principalTable: "app_users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "command_requests",
                schema: "erp",
                columns: table => new
                {
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    operation = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    request_id = table.Column<Guid>(type: "uuid", nullable: false),
                    payload_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    result_reference = table.Column<string>(type: "jsonb", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_command_requests", x => new { x.actor_id, x.operation, x.request_id });
                    table.ForeignKey(
                        name: "FK_command_requests_app_users_actor_id",
                        column: x => x.actor_id,
                        principalSchema: "erp",
                        principalTable: "app_users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "employees",
                schema: "erp",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    code = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    name = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    demo_base_salary = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    leave_allowance = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    active = table.Column<bool>(type: "boolean", nullable: false),
                    version = table.Column<long>(type: "bigint", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_employees", x => x.id);
                    table.CheckConstraint("ck_employees_values", "demo_base_salary >= 0 AND leave_allowance >= 0");
                    table.ForeignKey(
                        name: "FK_employees_app_users_created_by",
                        column: x => x.created_by,
                        principalSchema: "erp",
                        principalTable: "app_users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_employees_app_users_user_id",
                        column: x => x.user_id,
                        principalSchema: "erp",
                        principalTable: "app_users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "energy_factors",
                schema: "erp",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    carrier = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    from_unit = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    to_unit = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    factor = table.Column<decimal>(type: "numeric(18,8)", precision: 18, scale: 8, nullable: false),
                    source = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    factor_version = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    valid_from = table.Column<DateOnly>(type: "date", nullable: false),
                    valid_to = table.Column<DateOnly>(type: "date", nullable: true),
                    version = table.Column<long>(type: "bigint", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_energy_factors", x => x.id);
                    table.CheckConstraint("ck_energy_factors_values", "factor > 0 AND (valid_to IS NULL OR valid_to >= valid_from)");
                    table.ForeignKey(
                        name: "FK_energy_factors_app_users_created_by",
                        column: x => x.created_by,
                        principalSchema: "erp",
                        principalTable: "app_users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "journal_entries",
                schema: "erp",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    reference = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    source_type = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    source_id = table.Column<Guid>(type: "uuid", nullable: false),
                    reversal_of = table.Column<Guid>(type: "uuid", nullable: true),
                    posted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    request_id = table.Column<Guid>(type: "uuid", nullable: false),
                    reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    version = table.Column<long>(type: "bigint", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_journal_entries", x => x.id);
                    table.ForeignKey(
                        name: "FK_journal_entries_app_users_created_by",
                        column: x => x.created_by,
                        principalSchema: "erp",
                        principalTable: "app_users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_journal_entries_journal_entries_reversal_of",
                        column: x => x.reversal_of,
                        principalSchema: "erp",
                        principalTable: "journal_entries",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "permissions",
                schema: "erp",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    code = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    version = table.Column<long>(type: "bigint", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_permissions", x => x.id);
                    table.ForeignKey(
                        name: "FK_permissions_app_users_created_by",
                        column: x => x.created_by,
                        principalSchema: "erp",
                        principalTable: "app_users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "products",
                schema: "erp",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    code = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    name = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    unit = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    reorder_level = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    active = table.Column<bool>(type: "boolean", nullable: false),
                    version = table.Column<long>(type: "bigint", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_products", x => x.id);
                    table.CheckConstraint("ck_products_values", "reorder_level >= 0");
                    table.ForeignKey(
                        name: "FK_products_app_users_created_by",
                        column: x => x.created_by,
                        principalSchema: "erp",
                        principalTable: "app_users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "roles",
                schema: "erp",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    version = table.Column<long>(type: "bigint", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_roles", x => x.id);
                    table.ForeignKey(
                        name: "FK_roles_app_users_created_by",
                        column: x => x.created_by,
                        principalSchema: "erp",
                        principalTable: "app_users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "stock_movements",
                schema: "erp",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    source_type = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    source_id = table.Column<Guid>(type: "uuid", nullable: false),
                    reversal_of = table.Column<Guid>(type: "uuid", nullable: true),
                    posted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    request_id = table.Column<Guid>(type: "uuid", nullable: false),
                    reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    version = table.Column<long>(type: "bigint", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_stock_movements", x => x.id);
                    table.ForeignKey(
                        name: "FK_stock_movements_app_users_created_by",
                        column: x => x.created_by,
                        principalSchema: "erp",
                        principalTable: "app_users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_stock_movements_stock_movements_reversal_of",
                        column: x => x.reversal_of,
                        principalSchema: "erp",
                        principalTable: "stock_movements",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "transport_legs",
                schema: "erp",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    reference = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    mode = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    start_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    end_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    distance_km = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: true),
                    rate_litres_per100_km = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: true),
                    source_metadata = table.Column<string>(type: "jsonb", nullable: false),
                    version = table.Column<long>(type: "bigint", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_transport_legs", x => x.id);
                    table.CheckConstraint("ck_transport_legs_values", "end_at > start_at AND (distance_km IS NULL OR distance_km >= 0) AND (rate_litres_per100_km IS NULL OR rate_litres_per100_km >= 0)");
                    table.ForeignKey(
                        name: "FK_transport_legs_app_users_created_by",
                        column: x => x.created_by,
                        principalSchema: "erp",
                        principalTable: "app_users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "warehouses",
                schema: "erp",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    code = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    name = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    active = table.Column<bool>(type: "boolean", nullable: false),
                    version = table.Column<long>(type: "bigint", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_warehouses", x => x.id);
                    table.ForeignKey(
                        name: "FK_warehouses_app_users_created_by",
                        column: x => x.created_by,
                        principalSchema: "erp",
                        principalTable: "app_users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "orders",
                schema: "erp",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    number = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    kind = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    partner_id = table.Column<Guid>(type: "uuid", nullable: false),
                    status = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    net = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    tax = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    version = table.Column<long>(type: "bigint", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_orders", x => x.id);
                    table.CheckConstraint("ck_orders_values", "kind IN ('Sales','Purchase') AND status IN ('Draft','Confirmed','PendingApproval','Approved','Rejected','Fulfilled') AND net >= 0 AND tax >= 0");
                    table.ForeignKey(
                        name: "FK_orders_app_users_created_by",
                        column: x => x.created_by,
                        principalSchema: "erp",
                        principalTable: "app_users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_orders_business_partners_partner_id",
                        column: x => x.partner_id,
                        principalSchema: "erp",
                        principalTable: "business_partners",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "leave_requests",
                schema: "erp",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    employee_id = table.Column<Guid>(type: "uuid", nullable: false),
                    start_date = table.Column<DateOnly>(type: "date", nullable: false),
                    end_date = table.Column<DateOnly>(type: "date", nullable: false),
                    working_days = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    category = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    status = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    version = table.Column<long>(type: "bigint", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_leave_requests", x => x.id);
                    table.CheckConstraint("ck_leave_requests_values", "end_date >= start_date AND working_days > 0 AND status IN ('Pending','Approved','Rejected')");
                    table.ForeignKey(
                        name: "FK_leave_requests_app_users_created_by",
                        column: x => x.created_by,
                        principalSchema: "erp",
                        principalTable: "app_users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_leave_requests_employees_employee_id",
                        column: x => x.employee_id,
                        principalSchema: "erp",
                        principalTable: "employees",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "payroll_drafts",
                schema: "erp",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    employee_id = table.Column<Guid>(type: "uuid", nullable: false),
                    period = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    revision = table.Column<int>(type: "integer", nullable: false),
                    @base = table.Column<decimal>(name: "base", type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    overtime = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    demo_deductions = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    gross = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    source_snapshot = table.Column<string>(type: "jsonb", nullable: false),
                    version = table.Column<long>(type: "bigint", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_payroll_drafts", x => x.id);
                    table.CheckConstraint("ck_payroll_drafts_values", "revision > 0 AND base >= 0 AND overtime >= 0 AND demo_deductions >= 0");
                    table.ForeignKey(
                        name: "FK_payroll_drafts_app_users_created_by",
                        column: x => x.created_by,
                        principalSchema: "erp",
                        principalTable: "app_users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_payroll_drafts_employees_employee_id",
                        column: x => x.employee_id,
                        principalSchema: "erp",
                        principalTable: "employees",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "time_entries",
                schema: "erp",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    employee_id = table.Column<Guid>(type: "uuid", nullable: false),
                    day = table.Column<DateOnly>(type: "date", nullable: false),
                    kind = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    hours = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    reviewed = table.Column<bool>(type: "boolean", nullable: false),
                    overtime_rate = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    version = table.Column<long>(type: "bigint", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_time_entries", x => x.id);
                    table.CheckConstraint("ck_time_entries_values", "hours >= 0 AND hours <= 24 AND overtime_rate >= 0 AND kind IN ('Normal','Overtime')");
                    table.ForeignKey(
                        name: "FK_time_entries_app_users_created_by",
                        column: x => x.created_by,
                        principalSchema: "erp",
                        principalTable: "app_users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_time_entries_employees_employee_id",
                        column: x => x.employee_id,
                        principalSchema: "erp",
                        principalTable: "employees",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "energy_observations",
                schema: "erp",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    carrier = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    unit = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    quantity = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: true),
                    start_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    end_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    evidence_status = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    source_key = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    source_metadata = table.Column<string>(type: "jsonb", nullable: false),
                    factor_id = table.Column<Guid>(type: "uuid", nullable: true),
                    supersedes_id = table.Column<Guid>(type: "uuid", nullable: true),
                    version = table.Column<long>(type: "bigint", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_energy_observations", x => x.id);
                    table.CheckConstraint("ck_energy_observations_values", "end_at > start_at AND ((evidence_status = 'Unknown' AND quantity IS NULL) OR (evidence_status IN ('Measured','Estimated') AND quantity >= 0))");
                    table.ForeignKey(
                        name: "FK_energy_observations_app_users_created_by",
                        column: x => x.created_by,
                        principalSchema: "erp",
                        principalTable: "app_users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_energy_observations_energy_factors_factor_id",
                        column: x => x.factor_id,
                        principalSchema: "erp",
                        principalTable: "energy_factors",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_energy_observations_energy_observations_supersedes_id",
                        column: x => x.supersedes_id,
                        principalSchema: "erp",
                        principalTable: "energy_observations",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "journal_lines",
                schema: "erp",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    journal_id = table.Column<Guid>(type: "uuid", nullable: false),
                    account_id = table.Column<Guid>(type: "uuid", nullable: false),
                    debit = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    credit = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    version = table.Column<long>(type: "bigint", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_journal_lines", x => x.id);
                    table.CheckConstraint("ck_journal_lines_values", "debit >= 0 AND credit >= 0 AND ((debit > 0 AND credit = 0) OR (credit > 0 AND debit = 0))");
                    table.ForeignKey(
                        name: "FK_journal_lines_accounts_account_id",
                        column: x => x.account_id,
                        principalSchema: "erp",
                        principalTable: "accounts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_journal_lines_app_users_created_by",
                        column: x => x.created_by,
                        principalSchema: "erp",
                        principalTable: "app_users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_journal_lines_journal_entries_journal_id",
                        column: x => x.journal_id,
                        principalSchema: "erp",
                        principalTable: "journal_entries",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "payments",
                schema: "erp",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    partner_id = table.Column<Guid>(type: "uuid", nullable: false),
                    cash_account_id = table.Column<Guid>(type: "uuid", nullable: false),
                    amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    journal_id = table.Column<Guid>(type: "uuid", nullable: false),
                    request_id = table.Column<Guid>(type: "uuid", nullable: false),
                    version = table.Column<long>(type: "bigint", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_payments", x => x.id);
                    table.CheckConstraint("ck_payments_values", "amount > 0");
                    table.ForeignKey(
                        name: "FK_payments_accounts_cash_account_id",
                        column: x => x.cash_account_id,
                        principalSchema: "erp",
                        principalTable: "accounts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_payments_app_users_created_by",
                        column: x => x.created_by,
                        principalSchema: "erp",
                        principalTable: "app_users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_payments_business_partners_partner_id",
                        column: x => x.partner_id,
                        principalSchema: "erp",
                        principalTable: "business_partners",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_payments_journal_entries_journal_id",
                        column: x => x.journal_id,
                        principalSchema: "erp",
                        principalTable: "journal_entries",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "boms",
                schema: "erp",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    product_id = table.Column<Guid>(type: "uuid", nullable: false),
                    recipe_version = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    labor_per_unit = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    overhead_per_unit = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    active = table.Column<bool>(type: "boolean", nullable: false),
                    version = table.Column<long>(type: "bigint", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_boms", x => x.id);
                    table.CheckConstraint("ck_boms_values", "labor_per_unit >= 0 AND overhead_per_unit >= 0");
                    table.ForeignKey(
                        name: "FK_boms_app_users_created_by",
                        column: x => x.created_by,
                        principalSchema: "erp",
                        principalTable: "app_users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_boms_products_product_id",
                        column: x => x.product_id,
                        principalSchema: "erp",
                        principalTable: "products",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "role_permissions",
                schema: "erp",
                columns: table => new
                {
                    role_id = table.Column<Guid>(type: "uuid", nullable: false),
                    permission_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_role_permissions", x => new { x.role_id, x.permission_id });
                    table.ForeignKey(
                        name: "FK_role_permissions_permissions_permission_id",
                        column: x => x.permission_id,
                        principalSchema: "erp",
                        principalTable: "permissions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_role_permissions_roles_role_id",
                        column: x => x.role_id,
                        principalSchema: "erp",
                        principalTable: "roles",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "user_roles",
                schema: "erp",
                columns: table => new
                {
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    role_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_user_roles", x => new { x.user_id, x.role_id });
                    table.ForeignKey(
                        name: "FK_user_roles_app_users_user_id",
                        column: x => x.user_id,
                        principalSchema: "erp",
                        principalTable: "app_users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_user_roles_roles_role_id",
                        column: x => x.role_id,
                        principalSchema: "erp",
                        principalTable: "roles",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "stock_balances",
                schema: "erp",
                columns: table => new
                {
                    product_id = table.Column<Guid>(type: "uuid", nullable: false),
                    warehouse_id = table.Column<Guid>(type: "uuid", nullable: false),
                    quantity = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    inventory_value = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    version = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_stock_balances", x => new { x.product_id, x.warehouse_id });
                    table.CheckConstraint("ck_stock_balances_values", "quantity >= 0 AND inventory_value >= 0 AND (quantity > 0 OR inventory_value = 0)");
                    table.ForeignKey(
                        name: "FK_stock_balances_products_product_id",
                        column: x => x.product_id,
                        principalSchema: "erp",
                        principalTable: "products",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_stock_balances_warehouses_warehouse_id",
                        column: x => x.warehouse_id,
                        principalSchema: "erp",
                        principalTable: "warehouses",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "stock_lines",
                schema: "erp",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    movement_id = table.Column<Guid>(type: "uuid", nullable: false),
                    product_id = table.Column<Guid>(type: "uuid", nullable: false),
                    warehouse_id = table.Column<Guid>(type: "uuid", nullable: false),
                    signed_quantity = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    signed_value = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    version = table.Column<long>(type: "bigint", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_stock_lines", x => x.id);
                    table.CheckConstraint("ck_stock_lines_values", "signed_quantity <> 0 AND ((signed_quantity > 0 AND signed_value >= 0) OR (signed_quantity < 0 AND signed_value <= 0))");
                    table.ForeignKey(
                        name: "FK_stock_lines_app_users_created_by",
                        column: x => x.created_by,
                        principalSchema: "erp",
                        principalTable: "app_users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_stock_lines_products_product_id",
                        column: x => x.product_id,
                        principalSchema: "erp",
                        principalTable: "products",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_stock_lines_stock_movements_movement_id",
                        column: x => x.movement_id,
                        principalSchema: "erp",
                        principalTable: "stock_movements",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_stock_lines_warehouses_warehouse_id",
                        column: x => x.warehouse_id,
                        principalSchema: "erp",
                        principalTable: "warehouses",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "deliveries",
                schema: "erp",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    order_id = table.Column<Guid>(type: "uuid", nullable: false),
                    warehouse_id = table.Column<Guid>(type: "uuid", nullable: false),
                    movement_id = table.Column<Guid>(type: "uuid", nullable: false),
                    journal_id = table.Column<Guid>(type: "uuid", nullable: false),
                    request_id = table.Column<Guid>(type: "uuid", nullable: false),
                    version = table.Column<long>(type: "bigint", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_deliveries", x => x.id);
                    table.ForeignKey(
                        name: "FK_deliveries_app_users_created_by",
                        column: x => x.created_by,
                        principalSchema: "erp",
                        principalTable: "app_users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_deliveries_journal_entries_journal_id",
                        column: x => x.journal_id,
                        principalSchema: "erp",
                        principalTable: "journal_entries",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_deliveries_orders_order_id",
                        column: x => x.order_id,
                        principalSchema: "erp",
                        principalTable: "orders",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_deliveries_stock_movements_movement_id",
                        column: x => x.movement_id,
                        principalSchema: "erp",
                        principalTable: "stock_movements",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_deliveries_warehouses_warehouse_id",
                        column: x => x.warehouse_id,
                        principalSchema: "erp",
                        principalTable: "warehouses",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "order_lines",
                schema: "erp",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    order_id = table.Column<Guid>(type: "uuid", nullable: false),
                    product_id = table.Column<Guid>(type: "uuid", nullable: false),
                    quantity = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    unit_price = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    demo_tax_rate = table.Column<decimal>(type: "numeric(18,6)", precision: 18, scale: 6, nullable: false),
                    version = table.Column<long>(type: "bigint", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_order_lines", x => x.id);
                    table.CheckConstraint("ck_order_lines_values", "quantity > 0 AND unit_price >= 0 AND demo_tax_rate BETWEEN 0 AND 1");
                    table.ForeignKey(
                        name: "FK_order_lines_app_users_created_by",
                        column: x => x.created_by,
                        principalSchema: "erp",
                        principalTable: "app_users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_order_lines_orders_order_id",
                        column: x => x.order_id,
                        principalSchema: "erp",
                        principalTable: "orders",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_order_lines_products_product_id",
                        column: x => x.product_id,
                        principalSchema: "erp",
                        principalTable: "products",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "purchase_decisions",
                schema: "erp",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    order_id = table.Column<Guid>(type: "uuid", nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    decision = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    order_version = table.Column<long>(type: "bigint", nullable: false),
                    decided_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    version = table.Column<long>(type: "bigint", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_purchase_decisions", x => x.id);
                    table.ForeignKey(
                        name: "FK_purchase_decisions_app_users_actor_id",
                        column: x => x.actor_id,
                        principalSchema: "erp",
                        principalTable: "app_users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_purchase_decisions_app_users_created_by",
                        column: x => x.created_by,
                        principalSchema: "erp",
                        principalTable: "app_users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_purchase_decisions_orders_order_id",
                        column: x => x.order_id,
                        principalSchema: "erp",
                        principalTable: "orders",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "receipts",
                schema: "erp",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    order_id = table.Column<Guid>(type: "uuid", nullable: false),
                    warehouse_id = table.Column<Guid>(type: "uuid", nullable: false),
                    movement_id = table.Column<Guid>(type: "uuid", nullable: false),
                    journal_id = table.Column<Guid>(type: "uuid", nullable: false),
                    request_id = table.Column<Guid>(type: "uuid", nullable: false),
                    version = table.Column<long>(type: "bigint", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_receipts", x => x.id);
                    table.ForeignKey(
                        name: "FK_receipts_app_users_created_by",
                        column: x => x.created_by,
                        principalSchema: "erp",
                        principalTable: "app_users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_receipts_journal_entries_journal_id",
                        column: x => x.journal_id,
                        principalSchema: "erp",
                        principalTable: "journal_entries",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_receipts_orders_order_id",
                        column: x => x.order_id,
                        principalSchema: "erp",
                        principalTable: "orders",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_receipts_stock_movements_movement_id",
                        column: x => x.movement_id,
                        principalSchema: "erp",
                        principalTable: "stock_movements",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_receipts_warehouses_warehouse_id",
                        column: x => x.warehouse_id,
                        principalSchema: "erp",
                        principalTable: "warehouses",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "leave_decisions",
                schema: "erp",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    leave_request_id = table.Column<Guid>(type: "uuid", nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    decision = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    decided_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    version = table.Column<long>(type: "bigint", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_leave_decisions", x => x.id);
                    table.ForeignKey(
                        name: "FK_leave_decisions_app_users_actor_id",
                        column: x => x.actor_id,
                        principalSchema: "erp",
                        principalTable: "app_users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_leave_decisions_app_users_created_by",
                        column: x => x.created_by,
                        principalSchema: "erp",
                        principalTable: "app_users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_leave_decisions_leave_requests_leave_request_id",
                        column: x => x.leave_request_id,
                        principalSchema: "erp",
                        principalTable: "leave_requests",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "bom_components",
                schema: "erp",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    bom_id = table.Column<Guid>(type: "uuid", nullable: false),
                    component_id = table.Column<Guid>(type: "uuid", nullable: false),
                    quantity_per_unit = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    version = table.Column<long>(type: "bigint", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_bom_components", x => x.id);
                    table.CheckConstraint("ck_bom_components_values", "quantity_per_unit > 0");
                    table.ForeignKey(
                        name: "FK_bom_components_app_users_created_by",
                        column: x => x.created_by,
                        principalSchema: "erp",
                        principalTable: "app_users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_bom_components_boms_bom_id",
                        column: x => x.bom_id,
                        principalSchema: "erp",
                        principalTable: "boms",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_bom_components_products_component_id",
                        column: x => x.component_id,
                        principalSchema: "erp",
                        principalTable: "products",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "production_orders",
                schema: "erp",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    number = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    bom_id = table.Column<Guid>(type: "uuid", nullable: false),
                    warehouse_id = table.Column<Guid>(type: "uuid", nullable: false),
                    planned = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    accepted = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    rejected = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    status = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    total_cost = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    movement_id = table.Column<Guid>(type: "uuid", nullable: true),
                    journal_id = table.Column<Guid>(type: "uuid", nullable: true),
                    version = table.Column<long>(type: "bigint", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_production_orders", x => x.id);
                    table.CheckConstraint("ck_production_orders_values", "planned > 0 AND accepted >= 0 AND rejected >= 0 AND total_cost >= 0");
                    table.ForeignKey(
                        name: "FK_production_orders_app_users_created_by",
                        column: x => x.created_by,
                        principalSchema: "erp",
                        principalTable: "app_users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_production_orders_boms_bom_id",
                        column: x => x.bom_id,
                        principalSchema: "erp",
                        principalTable: "boms",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_production_orders_journal_entries_journal_id",
                        column: x => x.journal_id,
                        principalSchema: "erp",
                        principalTable: "journal_entries",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_production_orders_stock_movements_movement_id",
                        column: x => x.movement_id,
                        principalSchema: "erp",
                        principalTable: "stock_movements",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_production_orders_warehouses_warehouse_id",
                        column: x => x.warehouse_id,
                        principalSchema: "erp",
                        principalTable: "warehouses",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "delivery_lines",
                schema: "erp",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    delivery_id = table.Column<Guid>(type: "uuid", nullable: false),
                    order_line_id = table.Column<Guid>(type: "uuid", nullable: false),
                    quantity = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    version = table.Column<long>(type: "bigint", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_delivery_lines", x => x.id);
                    table.CheckConstraint("ck_delivery_lines_values", "quantity > 0");
                    table.ForeignKey(
                        name: "FK_delivery_lines_app_users_created_by",
                        column: x => x.created_by,
                        principalSchema: "erp",
                        principalTable: "app_users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_delivery_lines_deliveries_delivery_id",
                        column: x => x.delivery_id,
                        principalSchema: "erp",
                        principalTable: "deliveries",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_delivery_lines_order_lines_order_line_id",
                        column: x => x.order_line_id,
                        principalSchema: "erp",
                        principalTable: "order_lines",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "invoices",
                schema: "erp",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    number = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    partner_id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    order_id = table.Column<Guid>(type: "uuid", nullable: true),
                    receipt_id = table.Column<Guid>(type: "uuid", nullable: true),
                    journal_id = table.Column<Guid>(type: "uuid", nullable: false),
                    total = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    status = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    version = table.Column<long>(type: "bigint", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_invoices", x => x.id);
                    table.CheckConstraint("ck_invoices_values", "kind IN ('Sale','Purchase') AND total > 0");
                    table.ForeignKey(
                        name: "FK_invoices_app_users_created_by",
                        column: x => x.created_by,
                        principalSchema: "erp",
                        principalTable: "app_users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_invoices_business_partners_partner_id",
                        column: x => x.partner_id,
                        principalSchema: "erp",
                        principalTable: "business_partners",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_invoices_journal_entries_journal_id",
                        column: x => x.journal_id,
                        principalSchema: "erp",
                        principalTable: "journal_entries",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_invoices_orders_order_id",
                        column: x => x.order_id,
                        principalSchema: "erp",
                        principalTable: "orders",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_invoices_receipts_receipt_id",
                        column: x => x.receipt_id,
                        principalSchema: "erp",
                        principalTable: "receipts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "receipt_lines",
                schema: "erp",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    receipt_id = table.Column<Guid>(type: "uuid", nullable: false),
                    order_line_id = table.Column<Guid>(type: "uuid", nullable: false),
                    quantity = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    unit_cost = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    version = table.Column<long>(type: "bigint", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_receipt_lines", x => x.id);
                    table.CheckConstraint("ck_receipt_lines_values", "quantity > 0 AND unit_cost >= 0");
                    table.ForeignKey(
                        name: "FK_receipt_lines_app_users_created_by",
                        column: x => x.created_by,
                        principalSchema: "erp",
                        principalTable: "app_users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_receipt_lines_order_lines_order_line_id",
                        column: x => x.order_line_id,
                        principalSchema: "erp",
                        principalTable: "order_lines",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_receipt_lines_receipts_receipt_id",
                        column: x => x.receipt_id,
                        principalSchema: "erp",
                        principalTable: "receipts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "transport_shares",
                schema: "erp",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    leg_id = table.Column<Guid>(type: "uuid", nullable: false),
                    delivery_id = table.Column<Guid>(type: "uuid", nullable: true),
                    receipt_id = table.Column<Guid>(type: "uuid", nullable: true),
                    movement_id = table.Column<Guid>(type: "uuid", nullable: true),
                    share = table.Column<decimal>(type: "numeric(18,6)", precision: 18, scale: 6, nullable: false),
                    basis = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    transported_units = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: true),
                    unit = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: true),
                    version = table.Column<long>(type: "bigint", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_transport_shares", x => x.id);
                    table.CheckConstraint("ck_transport_shares_values", "num_nonnulls(delivery_id, receipt_id, movement_id) = 1 AND share > 0 AND share <= 1 AND (transported_units IS NULL OR transported_units > 0)");
                    table.ForeignKey(
                        name: "FK_transport_shares_app_users_created_by",
                        column: x => x.created_by,
                        principalSchema: "erp",
                        principalTable: "app_users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_transport_shares_deliveries_delivery_id",
                        column: x => x.delivery_id,
                        principalSchema: "erp",
                        principalTable: "deliveries",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_transport_shares_receipts_receipt_id",
                        column: x => x.receipt_id,
                        principalSchema: "erp",
                        principalTable: "receipts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_transport_shares_stock_movements_movement_id",
                        column: x => x.movement_id,
                        principalSchema: "erp",
                        principalTable: "stock_movements",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_transport_shares_transport_legs_leg_id",
                        column: x => x.leg_id,
                        principalSchema: "erp",
                        principalTable: "transport_legs",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "energy_allocations",
                schema: "erp",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    observation_id = table.Column<Guid>(type: "uuid", nullable: false),
                    production_order_id = table.Column<Guid>(type: "uuid", nullable: true),
                    warehouse_id = table.Column<Guid>(type: "uuid", nullable: true),
                    leg_id = table.Column<Guid>(type: "uuid", nullable: true),
                    quantity = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    basis = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    version = table.Column<long>(type: "bigint", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_energy_allocations", x => x.id);
                    table.CheckConstraint("ck_energy_allocations_values", "num_nonnulls(production_order_id, warehouse_id, leg_id) = 1 AND quantity > 0");
                    table.ForeignKey(
                        name: "FK_energy_allocations_app_users_created_by",
                        column: x => x.created_by,
                        principalSchema: "erp",
                        principalTable: "app_users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_energy_allocations_energy_observations_observation_id",
                        column: x => x.observation_id,
                        principalSchema: "erp",
                        principalTable: "energy_observations",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_energy_allocations_production_orders_production_order_id",
                        column: x => x.production_order_id,
                        principalSchema: "erp",
                        principalTable: "production_orders",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_energy_allocations_transport_legs_leg_id",
                        column: x => x.leg_id,
                        principalSchema: "erp",
                        principalTable: "transport_legs",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_energy_allocations_warehouses_warehouse_id",
                        column: x => x.warehouse_id,
                        principalSchema: "erp",
                        principalTable: "warehouses",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "production_consumption",
                schema: "erp",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    production_order_id = table.Column<Guid>(type: "uuid", nullable: false),
                    product_id = table.Column<Guid>(type: "uuid", nullable: false),
                    planned_quantity = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    actual_quantity = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    movement_line_id = table.Column<Guid>(type: "uuid", nullable: false),
                    version = table.Column<long>(type: "bigint", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_production_consumption", x => x.id);
                    table.CheckConstraint("ck_production_consumption_values", "planned_quantity > 0 AND actual_quantity > 0");
                    table.ForeignKey(
                        name: "FK_production_consumption_app_users_created_by",
                        column: x => x.created_by,
                        principalSchema: "erp",
                        principalTable: "app_users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_production_consumption_production_orders_production_order_id",
                        column: x => x.production_order_id,
                        principalSchema: "erp",
                        principalTable: "production_orders",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_production_consumption_products_product_id",
                        column: x => x.product_id,
                        principalSchema: "erp",
                        principalTable: "products",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_production_consumption_stock_lines_movement_line_id",
                        column: x => x.movement_line_id,
                        principalSchema: "erp",
                        principalTable: "stock_lines",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "allocations",
                schema: "erp",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    payment_id = table.Column<Guid>(type: "uuid", nullable: false),
                    invoice_id = table.Column<Guid>(type: "uuid", nullable: false),
                    amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    version = table.Column<long>(type: "bigint", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_allocations", x => x.id);
                    table.CheckConstraint("ck_allocations_values", "amount > 0");
                    table.ForeignKey(
                        name: "FK_allocations_app_users_created_by",
                        column: x => x.created_by,
                        principalSchema: "erp",
                        principalTable: "app_users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_allocations_invoices_invoice_id",
                        column: x => x.invoice_id,
                        principalSchema: "erp",
                        principalTable: "invoices",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_allocations_payments_payment_id",
                        column: x => x.payment_id,
                        principalSchema: "erp",
                        principalTable: "payments",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "invoice_lines",
                schema: "erp",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    invoice_id = table.Column<Guid>(type: "uuid", nullable: false),
                    product_id = table.Column<Guid>(type: "uuid", nullable: false),
                    quantity = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    unit_price = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    demo_tax_rate = table.Column<decimal>(type: "numeric(18,6)", precision: 18, scale: 6, nullable: false),
                    net = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    tax = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    version = table.Column<long>(type: "bigint", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_invoice_lines", x => x.id);
                    table.CheckConstraint("ck_invoice_lines_values", "quantity > 0 AND unit_price >= 0 AND demo_tax_rate BETWEEN 0 AND 1 AND net >= 0 AND tax >= 0");
                    table.ForeignKey(
                        name: "FK_invoice_lines_app_users_created_by",
                        column: x => x.created_by,
                        principalSchema: "erp",
                        principalTable: "app_users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_invoice_lines_invoices_invoice_id",
                        column: x => x.invoice_id,
                        principalSchema: "erp",
                        principalTable: "invoices",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_invoice_lines_products_product_id",
                        column: x => x.product_id,
                        principalSchema: "erp",
                        principalTable: "products",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_accounts_code",
                schema: "erp",
                table: "accounts",
                column: "code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_accounts_created_by",
                schema: "erp",
                table: "accounts",
                column: "created_by");

            migrationBuilder.CreateIndex(
                name: "IX_allocations_created_by",
                schema: "erp",
                table: "allocations",
                column: "created_by");

            migrationBuilder.CreateIndex(
                name: "IX_allocations_invoice_id",
                schema: "erp",
                table: "allocations",
                column: "invoice_id");

            migrationBuilder.CreateIndex(
                name: "IX_allocations_payment_id",
                schema: "erp",
                table: "allocations",
                column: "payment_id");

            migrationBuilder.CreateIndex(
                name: "IX_app_users_created_by",
                schema: "erp",
                table: "app_users",
                column: "created_by");

            migrationBuilder.CreateIndex(
                name: "IX_audit_events_actor_id",
                schema: "erp",
                table: "audit_events",
                column: "actor_id");

            migrationBuilder.CreateIndex(
                name: "IX_audit_events_created_by",
                schema: "erp",
                table: "audit_events",
                column: "created_by");

            migrationBuilder.CreateIndex(
                name: "IX_bom_components_bom_id_component_id",
                schema: "erp",
                table: "bom_components",
                columns: new[] { "bom_id", "component_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_bom_components_component_id",
                schema: "erp",
                table: "bom_components",
                column: "component_id");

            migrationBuilder.CreateIndex(
                name: "IX_bom_components_created_by",
                schema: "erp",
                table: "bom_components",
                column: "created_by");

            migrationBuilder.CreateIndex(
                name: "IX_boms_created_by",
                schema: "erp",
                table: "boms",
                column: "created_by");

            migrationBuilder.CreateIndex(
                name: "IX_boms_product_id_recipe_version",
                schema: "erp",
                table: "boms",
                columns: new[] { "product_id", "recipe_version" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_business_partners_code",
                schema: "erp",
                table: "business_partners",
                column: "code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_business_partners_created_by",
                schema: "erp",
                table: "business_partners",
                column: "created_by");

            migrationBuilder.CreateIndex(
                name: "IX_deliveries_created_by",
                schema: "erp",
                table: "deliveries",
                column: "created_by");

            migrationBuilder.CreateIndex(
                name: "IX_deliveries_journal_id",
                schema: "erp",
                table: "deliveries",
                column: "journal_id");

            migrationBuilder.CreateIndex(
                name: "IX_deliveries_movement_id",
                schema: "erp",
                table: "deliveries",
                column: "movement_id");

            migrationBuilder.CreateIndex(
                name: "IX_deliveries_order_id",
                schema: "erp",
                table: "deliveries",
                column: "order_id");

            migrationBuilder.CreateIndex(
                name: "IX_deliveries_request_id",
                schema: "erp",
                table: "deliveries",
                column: "request_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_deliveries_warehouse_id",
                schema: "erp",
                table: "deliveries",
                column: "warehouse_id");

            migrationBuilder.CreateIndex(
                name: "IX_delivery_lines_created_by",
                schema: "erp",
                table: "delivery_lines",
                column: "created_by");

            migrationBuilder.CreateIndex(
                name: "IX_delivery_lines_delivery_id",
                schema: "erp",
                table: "delivery_lines",
                column: "delivery_id");

            migrationBuilder.CreateIndex(
                name: "IX_delivery_lines_order_line_id",
                schema: "erp",
                table: "delivery_lines",
                column: "order_line_id");

            migrationBuilder.CreateIndex(
                name: "IX_employees_code",
                schema: "erp",
                table: "employees",
                column: "code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_employees_created_by",
                schema: "erp",
                table: "employees",
                column: "created_by");

            migrationBuilder.CreateIndex(
                name: "IX_employees_user_id",
                schema: "erp",
                table: "employees",
                column: "user_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_energy_allocations_created_by",
                schema: "erp",
                table: "energy_allocations",
                column: "created_by");

            migrationBuilder.CreateIndex(
                name: "IX_energy_allocations_leg_id",
                schema: "erp",
                table: "energy_allocations",
                column: "leg_id");

            migrationBuilder.CreateIndex(
                name: "IX_energy_allocations_observation_id",
                schema: "erp",
                table: "energy_allocations",
                column: "observation_id");

            migrationBuilder.CreateIndex(
                name: "IX_energy_allocations_production_order_id",
                schema: "erp",
                table: "energy_allocations",
                column: "production_order_id");

            migrationBuilder.CreateIndex(
                name: "IX_energy_allocations_warehouse_id",
                schema: "erp",
                table: "energy_allocations",
                column: "warehouse_id");

            migrationBuilder.CreateIndex(
                name: "IX_energy_factors_carrier_from_unit_to_unit_factor_version",
                schema: "erp",
                table: "energy_factors",
                columns: new[] { "carrier", "from_unit", "to_unit", "factor_version" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_energy_factors_created_by",
                schema: "erp",
                table: "energy_factors",
                column: "created_by");

            migrationBuilder.CreateIndex(
                name: "IX_energy_observations_carrier_start_at_end_at",
                schema: "erp",
                table: "energy_observations",
                columns: new[] { "carrier", "start_at", "end_at" });

            migrationBuilder.CreateIndex(
                name: "IX_energy_observations_created_by",
                schema: "erp",
                table: "energy_observations",
                column: "created_by");

            migrationBuilder.CreateIndex(
                name: "IX_energy_observations_factor_id",
                schema: "erp",
                table: "energy_observations",
                column: "factor_id");

            migrationBuilder.CreateIndex(
                name: "IX_energy_observations_source_key",
                schema: "erp",
                table: "energy_observations",
                column: "source_key",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_energy_observations_supersedes_id",
                schema: "erp",
                table: "energy_observations",
                column: "supersedes_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_invoice_lines_created_by",
                schema: "erp",
                table: "invoice_lines",
                column: "created_by");

            migrationBuilder.CreateIndex(
                name: "IX_invoice_lines_invoice_id",
                schema: "erp",
                table: "invoice_lines",
                column: "invoice_id");

            migrationBuilder.CreateIndex(
                name: "IX_invoice_lines_product_id",
                schema: "erp",
                table: "invoice_lines",
                column: "product_id");

            migrationBuilder.CreateIndex(
                name: "IX_invoices_created_by",
                schema: "erp",
                table: "invoices",
                column: "created_by");

            migrationBuilder.CreateIndex(
                name: "IX_invoices_journal_id",
                schema: "erp",
                table: "invoices",
                column: "journal_id");

            migrationBuilder.CreateIndex(
                name: "IX_invoices_kind_partner_id_number",
                schema: "erp",
                table: "invoices",
                columns: new[] { "kind", "partner_id", "number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_invoices_order_id",
                schema: "erp",
                table: "invoices",
                column: "order_id");

            migrationBuilder.CreateIndex(
                name: "IX_invoices_partner_id",
                schema: "erp",
                table: "invoices",
                column: "partner_id");

            migrationBuilder.CreateIndex(
                name: "IX_invoices_receipt_id",
                schema: "erp",
                table: "invoices",
                column: "receipt_id");

            migrationBuilder.CreateIndex(
                name: "IX_journal_entries_created_by",
                schema: "erp",
                table: "journal_entries",
                column: "created_by");

            migrationBuilder.CreateIndex(
                name: "IX_journal_entries_reference",
                schema: "erp",
                table: "journal_entries",
                column: "reference",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_journal_entries_request_id",
                schema: "erp",
                table: "journal_entries",
                column: "request_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_journal_entries_reversal_of",
                schema: "erp",
                table: "journal_entries",
                column: "reversal_of",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_journal_entries_source_type_source_id_posted_at",
                schema: "erp",
                table: "journal_entries",
                columns: new[] { "source_type", "source_id", "posted_at" });

            migrationBuilder.CreateIndex(
                name: "IX_journal_lines_account_id",
                schema: "erp",
                table: "journal_lines",
                column: "account_id");

            migrationBuilder.CreateIndex(
                name: "IX_journal_lines_created_by",
                schema: "erp",
                table: "journal_lines",
                column: "created_by");

            migrationBuilder.CreateIndex(
                name: "IX_journal_lines_journal_id",
                schema: "erp",
                table: "journal_lines",
                column: "journal_id");

            migrationBuilder.CreateIndex(
                name: "IX_leave_decisions_actor_id",
                schema: "erp",
                table: "leave_decisions",
                column: "actor_id");

            migrationBuilder.CreateIndex(
                name: "IX_leave_decisions_created_by",
                schema: "erp",
                table: "leave_decisions",
                column: "created_by");

            migrationBuilder.CreateIndex(
                name: "IX_leave_decisions_leave_request_id",
                schema: "erp",
                table: "leave_decisions",
                column: "leave_request_id");

            migrationBuilder.CreateIndex(
                name: "IX_leave_requests_created_by",
                schema: "erp",
                table: "leave_requests",
                column: "created_by");

            migrationBuilder.CreateIndex(
                name: "IX_leave_requests_employee_id_start_date",
                schema: "erp",
                table: "leave_requests",
                columns: new[] { "employee_id", "start_date" });

            migrationBuilder.CreateIndex(
                name: "IX_order_lines_created_by",
                schema: "erp",
                table: "order_lines",
                column: "created_by");

            migrationBuilder.CreateIndex(
                name: "IX_order_lines_order_id",
                schema: "erp",
                table: "order_lines",
                column: "order_id");

            migrationBuilder.CreateIndex(
                name: "IX_order_lines_product_id",
                schema: "erp",
                table: "order_lines",
                column: "product_id");

            migrationBuilder.CreateIndex(
                name: "IX_orders_created_by",
                schema: "erp",
                table: "orders",
                column: "created_by");

            migrationBuilder.CreateIndex(
                name: "IX_orders_number",
                schema: "erp",
                table: "orders",
                column: "number",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_orders_partner_id_status",
                schema: "erp",
                table: "orders",
                columns: new[] { "partner_id", "status" });

            migrationBuilder.CreateIndex(
                name: "IX_payments_cash_account_id",
                schema: "erp",
                table: "payments",
                column: "cash_account_id");

            migrationBuilder.CreateIndex(
                name: "IX_payments_created_by",
                schema: "erp",
                table: "payments",
                column: "created_by");

            migrationBuilder.CreateIndex(
                name: "IX_payments_journal_id",
                schema: "erp",
                table: "payments",
                column: "journal_id");

            migrationBuilder.CreateIndex(
                name: "IX_payments_partner_id",
                schema: "erp",
                table: "payments",
                column: "partner_id");

            migrationBuilder.CreateIndex(
                name: "IX_payments_request_id",
                schema: "erp",
                table: "payments",
                column: "request_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_payroll_drafts_created_by",
                schema: "erp",
                table: "payroll_drafts",
                column: "created_by");

            migrationBuilder.CreateIndex(
                name: "IX_payroll_drafts_employee_id_period_revision",
                schema: "erp",
                table: "payroll_drafts",
                columns: new[] { "employee_id", "period", "revision" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_permissions_code",
                schema: "erp",
                table: "permissions",
                column: "code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_permissions_created_by",
                schema: "erp",
                table: "permissions",
                column: "created_by");

            migrationBuilder.CreateIndex(
                name: "IX_production_consumption_created_by",
                schema: "erp",
                table: "production_consumption",
                column: "created_by");

            migrationBuilder.CreateIndex(
                name: "IX_production_consumption_movement_line_id",
                schema: "erp",
                table: "production_consumption",
                column: "movement_line_id");

            migrationBuilder.CreateIndex(
                name: "IX_production_consumption_product_id",
                schema: "erp",
                table: "production_consumption",
                column: "product_id");

            migrationBuilder.CreateIndex(
                name: "IX_production_consumption_production_order_id",
                schema: "erp",
                table: "production_consumption",
                column: "production_order_id");

            migrationBuilder.CreateIndex(
                name: "IX_production_orders_bom_id",
                schema: "erp",
                table: "production_orders",
                column: "bom_id");

            migrationBuilder.CreateIndex(
                name: "IX_production_orders_created_by",
                schema: "erp",
                table: "production_orders",
                column: "created_by");

            migrationBuilder.CreateIndex(
                name: "IX_production_orders_journal_id",
                schema: "erp",
                table: "production_orders",
                column: "journal_id");

            migrationBuilder.CreateIndex(
                name: "IX_production_orders_movement_id",
                schema: "erp",
                table: "production_orders",
                column: "movement_id");

            migrationBuilder.CreateIndex(
                name: "IX_production_orders_warehouse_id",
                schema: "erp",
                table: "production_orders",
                column: "warehouse_id");

            migrationBuilder.CreateIndex(
                name: "IX_products_code",
                schema: "erp",
                table: "products",
                column: "code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_products_created_by",
                schema: "erp",
                table: "products",
                column: "created_by");

            migrationBuilder.CreateIndex(
                name: "IX_purchase_decisions_actor_id",
                schema: "erp",
                table: "purchase_decisions",
                column: "actor_id");

            migrationBuilder.CreateIndex(
                name: "IX_purchase_decisions_created_by",
                schema: "erp",
                table: "purchase_decisions",
                column: "created_by");

            migrationBuilder.CreateIndex(
                name: "IX_purchase_decisions_order_id",
                schema: "erp",
                table: "purchase_decisions",
                column: "order_id");

            migrationBuilder.CreateIndex(
                name: "IX_receipt_lines_created_by",
                schema: "erp",
                table: "receipt_lines",
                column: "created_by");

            migrationBuilder.CreateIndex(
                name: "IX_receipt_lines_order_line_id",
                schema: "erp",
                table: "receipt_lines",
                column: "order_line_id");

            migrationBuilder.CreateIndex(
                name: "IX_receipt_lines_receipt_id",
                schema: "erp",
                table: "receipt_lines",
                column: "receipt_id");

            migrationBuilder.CreateIndex(
                name: "IX_receipts_created_by",
                schema: "erp",
                table: "receipts",
                column: "created_by");

            migrationBuilder.CreateIndex(
                name: "IX_receipts_journal_id",
                schema: "erp",
                table: "receipts",
                column: "journal_id");

            migrationBuilder.CreateIndex(
                name: "IX_receipts_movement_id",
                schema: "erp",
                table: "receipts",
                column: "movement_id");

            migrationBuilder.CreateIndex(
                name: "IX_receipts_order_id",
                schema: "erp",
                table: "receipts",
                column: "order_id");

            migrationBuilder.CreateIndex(
                name: "IX_receipts_request_id",
                schema: "erp",
                table: "receipts",
                column: "request_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_receipts_warehouse_id",
                schema: "erp",
                table: "receipts",
                column: "warehouse_id");

            migrationBuilder.CreateIndex(
                name: "IX_role_permissions_permission_id",
                schema: "erp",
                table: "role_permissions",
                column: "permission_id");

            migrationBuilder.CreateIndex(
                name: "IX_roles_created_by",
                schema: "erp",
                table: "roles",
                column: "created_by");

            migrationBuilder.CreateIndex(
                name: "IX_roles_name",
                schema: "erp",
                table: "roles",
                column: "name",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_stock_balances_warehouse_id",
                schema: "erp",
                table: "stock_balances",
                column: "warehouse_id");

            migrationBuilder.CreateIndex(
                name: "IX_stock_lines_created_by",
                schema: "erp",
                table: "stock_lines",
                column: "created_by");

            migrationBuilder.CreateIndex(
                name: "IX_stock_lines_movement_id",
                schema: "erp",
                table: "stock_lines",
                column: "movement_id");

            migrationBuilder.CreateIndex(
                name: "IX_stock_lines_product_id",
                schema: "erp",
                table: "stock_lines",
                column: "product_id");

            migrationBuilder.CreateIndex(
                name: "IX_stock_lines_warehouse_id",
                schema: "erp",
                table: "stock_lines",
                column: "warehouse_id");

            migrationBuilder.CreateIndex(
                name: "IX_stock_movements_created_by",
                schema: "erp",
                table: "stock_movements",
                column: "created_by");

            migrationBuilder.CreateIndex(
                name: "IX_stock_movements_request_id",
                schema: "erp",
                table: "stock_movements",
                column: "request_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_stock_movements_reversal_of",
                schema: "erp",
                table: "stock_movements",
                column: "reversal_of",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_stock_movements_source_type_source_id_posted_at",
                schema: "erp",
                table: "stock_movements",
                columns: new[] { "source_type", "source_id", "posted_at" });

            migrationBuilder.CreateIndex(
                name: "IX_time_entries_created_by",
                schema: "erp",
                table: "time_entries",
                column: "created_by");

            migrationBuilder.CreateIndex(
                name: "IX_time_entries_employee_id_day_kind",
                schema: "erp",
                table: "time_entries",
                columns: new[] { "employee_id", "day", "kind" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_transport_legs_created_by",
                schema: "erp",
                table: "transport_legs",
                column: "created_by");

            migrationBuilder.CreateIndex(
                name: "IX_transport_legs_reference",
                schema: "erp",
                table: "transport_legs",
                column: "reference",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_transport_shares_created_by",
                schema: "erp",
                table: "transport_shares",
                column: "created_by");

            migrationBuilder.CreateIndex(
                name: "IX_transport_shares_delivery_id",
                schema: "erp",
                table: "transport_shares",
                column: "delivery_id");

            migrationBuilder.CreateIndex(
                name: "IX_transport_shares_leg_id",
                schema: "erp",
                table: "transport_shares",
                column: "leg_id");

            migrationBuilder.CreateIndex(
                name: "IX_transport_shares_movement_id",
                schema: "erp",
                table: "transport_shares",
                column: "movement_id");

            migrationBuilder.CreateIndex(
                name: "IX_transport_shares_receipt_id",
                schema: "erp",
                table: "transport_shares",
                column: "receipt_id");

            migrationBuilder.CreateIndex(
                name: "IX_user_roles_role_id",
                schema: "erp",
                table: "user_roles",
                column: "role_id");

            migrationBuilder.CreateIndex(
                name: "IX_warehouses_code",
                schema: "erp",
                table: "warehouses",
                column: "code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_warehouses_created_by",
                schema: "erp",
                table: "warehouses",
                column: "created_by");
            migrationBuilder.Sql(DatabaseSecurity.LedgerProtection);
            foreach (var table in new[] { "boms", "bom_components", "energy_observations", "transport_legs", "stock_movements", "stock_lines", "journal_entries", "journal_lines", "deliveries", "delivery_lines", "receipts", "receipt_lines", "purchase_decisions", "leave_decisions", "invoice_lines", "payments", "allocations", "production_consumption", "payroll_drafts", "transport_shares", "energy_factors", "energy_allocations", "command_requests", "audit_events" })
                migrationBuilder.Sql($"CREATE TRIGGER protect_posted_record BEFORE UPDATE OR DELETE ON erp.\"{table}\" FOR EACH ROW EXECUTE FUNCTION erp.reject_posted_change()");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "allocations",
                schema: "erp");

            migrationBuilder.DropTable(
                name: "audit_events",
                schema: "erp");

            migrationBuilder.DropTable(
                name: "bom_components",
                schema: "erp");

            migrationBuilder.DropTable(
                name: "command_requests",
                schema: "erp");

            migrationBuilder.DropTable(
                name: "delivery_lines",
                schema: "erp");

            migrationBuilder.DropTable(
                name: "energy_allocations",
                schema: "erp");

            migrationBuilder.DropTable(
                name: "invoice_lines",
                schema: "erp");

            migrationBuilder.DropTable(
                name: "journal_lines",
                schema: "erp");

            migrationBuilder.DropTable(
                name: "leave_decisions",
                schema: "erp");

            migrationBuilder.DropTable(
                name: "payroll_drafts",
                schema: "erp");

            migrationBuilder.DropTable(
                name: "production_consumption",
                schema: "erp");

            migrationBuilder.DropTable(
                name: "purchase_decisions",
                schema: "erp");

            migrationBuilder.DropTable(
                name: "receipt_lines",
                schema: "erp");

            migrationBuilder.DropTable(
                name: "role_permissions",
                schema: "erp");

            migrationBuilder.DropTable(
                name: "stock_balances",
                schema: "erp");

            migrationBuilder.DropTable(
                name: "time_entries",
                schema: "erp");

            migrationBuilder.DropTable(
                name: "transport_shares",
                schema: "erp");

            migrationBuilder.DropTable(
                name: "user_roles",
                schema: "erp");

            migrationBuilder.DropTable(
                name: "payments",
                schema: "erp");

            migrationBuilder.DropTable(
                name: "energy_observations",
                schema: "erp");

            migrationBuilder.DropTable(
                name: "invoices",
                schema: "erp");

            migrationBuilder.DropTable(
                name: "leave_requests",
                schema: "erp");

            migrationBuilder.DropTable(
                name: "production_orders",
                schema: "erp");

            migrationBuilder.DropTable(
                name: "stock_lines",
                schema: "erp");

            migrationBuilder.DropTable(
                name: "order_lines",
                schema: "erp");

            migrationBuilder.DropTable(
                name: "permissions",
                schema: "erp");

            migrationBuilder.DropTable(
                name: "deliveries",
                schema: "erp");

            migrationBuilder.DropTable(
                name: "transport_legs",
                schema: "erp");

            migrationBuilder.DropTable(
                name: "roles",
                schema: "erp");

            migrationBuilder.DropTable(
                name: "accounts",
                schema: "erp");

            migrationBuilder.DropTable(
                name: "energy_factors",
                schema: "erp");

            migrationBuilder.DropTable(
                name: "receipts",
                schema: "erp");

            migrationBuilder.DropTable(
                name: "employees",
                schema: "erp");

            migrationBuilder.DropTable(
                name: "boms",
                schema: "erp");

            migrationBuilder.DropTable(
                name: "journal_entries",
                schema: "erp");

            migrationBuilder.DropTable(
                name: "orders",
                schema: "erp");

            migrationBuilder.DropTable(
                name: "stock_movements",
                schema: "erp");

            migrationBuilder.DropTable(
                name: "warehouses",
                schema: "erp");

            migrationBuilder.DropTable(
                name: "products",
                schema: "erp");

            migrationBuilder.DropTable(
                name: "business_partners",
                schema: "erp");

            migrationBuilder.DropTable(
                name: "app_users",
                schema: "erp");
        }
    }
}
