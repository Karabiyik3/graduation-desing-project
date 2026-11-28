using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Erp.Api.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Screening : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "band",
                schema: "erp",
                table: "job_applications",
                type: "character varying(160)",
                maxLength: 160,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "decision_note",
                schema: "erp",
                table: "job_applications",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "recommendation",
                schema: "erp",
                table: "job_applications",
                type: "character varying(160)",
                maxLength: 160,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "screening_results",
                schema: "erp",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    application_id = table.Column<Guid>(type: "uuid", nullable: false),
                    posting_version = table.Column<long>(type: "bigint", nullable: false),
                    rule_version = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    score = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: true),
                    band = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    recommendation = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    details = table.Column<string>(type: "jsonb", nullable: false),
                    computed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    version = table.Column<long>(type: "bigint", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_screening_results", x => x.id);
                    table.CheckConstraint("ck_screening_results_values", "(score IS NULL OR score BETWEEN 0 AND 100) AND band IN ('Strong','Medium','Weak','Unscored')");
                    table.ForeignKey(
                        name: "FK_screening_results_app_users_created_by",
                        column: x => x.created_by,
                        principalSchema: "erp",
                        principalTable: "app_users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_screening_results_job_applications_application_id",
                        column: x => x.application_id,
                        principalSchema: "erp",
                        principalTable: "job_applications",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.AddCheckConstraint(
                name: "ck_job_applications_screening",
                schema: "erp",
                table: "job_applications",
                sql: "(band IS NULL OR band IN ('Strong','Medium','Weak','Unscored')) AND (recommendation IS NULL OR recommendation IN ('Review','EliminationCandidate','ManualReview'))");

            migrationBuilder.CreateIndex(
                name: "IX_screening_results_application_id_computed_at",
                schema: "erp",
                table: "screening_results",
                columns: new[] { "application_id", "computed_at" });

            migrationBuilder.CreateIndex(
                name: "IX_screening_results_created_by",
                schema: "erp",
                table: "screening_results",
                column: "created_by");
        
            // Screening results are history: a new rule run adds a row, it never edits one.
            migrationBuilder.Sql("CREATE TRIGGER protect_posted_record BEFORE UPDATE OR DELETE ON erp.\"screening_results\" FOR EACH ROW EXECUTE FUNCTION erp.reject_posted_change()");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "screening_results",
                schema: "erp");

            migrationBuilder.DropCheckConstraint(
                name: "ck_job_applications_screening",
                schema: "erp",
                table: "job_applications");

            migrationBuilder.DropColumn(
                name: "band",
                schema: "erp",
                table: "job_applications");

            migrationBuilder.DropColumn(
                name: "decision_note",
                schema: "erp",
                table: "job_applications");

            migrationBuilder.DropColumn(
                name: "recommendation",
                schema: "erp",
                table: "job_applications");
        }
    }
}
