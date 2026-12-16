using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Erp.Api.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Recruitment : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "job_postings",
                schema: "erp",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    title = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    description = table.Column<string>(type: "text", nullable: false),
                    status = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    min_score = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    keywords = table.Column<string>(type: "jsonb", nullable: false),
                    version = table.Column<long>(type: "bigint", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_job_postings", x => x.id);
                    table.CheckConstraint("ck_job_postings_values", "status IN ('Draft','Open','Closed') AND min_score BETWEEN 0 AND 100 AND length(description) <= 20000");
                    table.ForeignKey(
                        name: "FK_job_postings_app_users_created_by",
                        column: x => x.created_by,
                        principalSchema: "erp",
                        principalTable: "app_users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "job_applications",
                schema: "erp",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    posting_id = table.Column<Guid>(type: "uuid", nullable: false),
                    candidate_name = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    email = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: true),
                    file_name = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    content_type = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    file_size = table.Column<int>(type: "integer", nullable: false),
                    file_hash = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    cv_text = table.Column<string>(type: "text", nullable: false),
                    extraction_status = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    status = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    score = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: true),
                    version = table.Column<long>(type: "bigint", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_job_applications", x => x.id);
                    table.CheckConstraint("ck_job_applications_values", "extraction_status IN ('Extracted','Unreadable') AND status IN ('New','Screened','Shortlisted','Interview','Rejected','Hired') AND file_size BETWEEN 1 AND 2097152 AND (score IS NULL OR score BETWEEN 0 AND 100) AND length(cv_text) <= 100000");
                    table.ForeignKey(
                        name: "FK_job_applications_app_users_created_by",
                        column: x => x.created_by,
                        principalSchema: "erp",
                        principalTable: "app_users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_job_applications_job_postings_posting_id",
                        column: x => x.posting_id,
                        principalSchema: "erp",
                        principalTable: "job_postings",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "application_files",
                schema: "erp",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    application_id = table.Column<Guid>(type: "uuid", nullable: false),
                    content = table.Column<byte[]>(type: "bytea", nullable: false),
                    version = table.Column<long>(type: "bigint", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_application_files", x => x.id);
                    table.ForeignKey(
                        name: "FK_application_files_app_users_created_by",
                        column: x => x.created_by,
                        principalSchema: "erp",
                        principalTable: "app_users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_application_files_job_applications_application_id",
                        column: x => x.application_id,
                        principalSchema: "erp",
                        principalTable: "job_applications",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_application_files_application_id",
                schema: "erp",
                table: "application_files",
                column: "application_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_application_files_created_by",
                schema: "erp",
                table: "application_files",
                column: "created_by");

            migrationBuilder.CreateIndex(
                name: "IX_job_applications_created_by",
                schema: "erp",
                table: "job_applications",
                column: "created_by");

            migrationBuilder.CreateIndex(
                name: "IX_job_applications_posting_id_file_hash",
                schema: "erp",
                table: "job_applications",
                columns: new[] { "posting_id", "file_hash" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_job_postings_created_by",
                schema: "erp",
                table: "job_postings",
                column: "created_by");
        
            // Stored CV files are immutable like other posted records.
            migrationBuilder.Sql("CREATE TRIGGER protect_posted_record BEFORE UPDATE OR DELETE ON erp.\"application_files\" FOR EACH ROW EXECUTE FUNCTION erp.reject_posted_change()");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "application_files",
                schema: "erp");

            migrationBuilder.DropTable(
                name: "job_applications",
                schema: "erp");

            migrationBuilder.DropTable(
                name: "job_postings",
                schema: "erp");
        }
    }
}
