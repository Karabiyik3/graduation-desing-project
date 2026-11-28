using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Erp.Api.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AiDocumentsRecruitment : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "anonymized_at",
                schema: "erp",
                table: "job_applications",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "application_ai_scores",
                schema: "erp",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    application_id = table.Column<Guid>(type: "uuid", nullable: false),
                    posting_version = table.Column<long>(type: "bigint", nullable: false),
                    model_id = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    similarity = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    computed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    version = table.Column<long>(type: "bigint", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_application_ai_scores", x => x.id);
                    table.CheckConstraint("ck_application_ai_scores_values", "similarity BETWEEN 0 AND 100");
                    table.ForeignKey(
                        name: "FK_application_ai_scores_app_users_created_by",
                        column: x => x.created_by,
                        principalSchema: "erp",
                        principalTable: "app_users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_application_ai_scores_job_applications_application_id",
                        column: x => x.application_id,
                        principalSchema: "erp",
                        principalTable: "job_applications",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "document_attachments",
                schema: "erp",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    owner_type = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    owner_id = table.Column<Guid>(type: "uuid", nullable: false),
                    file_name = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    content_type = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    file_size = table.Column<int>(type: "integer", nullable: false),
                    file_hash = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    extracted_text = table.Column<string>(type: "text", nullable: false),
                    extraction_status = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    content = table.Column<byte[]>(type: "bytea", nullable: false),
                    version = table.Column<long>(type: "bigint", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_document_attachments", x => x.id);
                    table.CheckConstraint("ck_document_attachments_values", "owner_type IN ('PurchaseOrder','Invoice','AiProposal') AND extraction_status IN ('Extracted','Unreadable') AND file_size > 0");
                    table.ForeignKey(
                        name: "FK_document_attachments_app_users_created_by",
                        column: x => x.created_by,
                        principalSchema: "erp",
                        principalTable: "app_users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_application_ai_scores_application_id_computed_at",
                schema: "erp",
                table: "application_ai_scores",
                columns: new[] { "application_id", "computed_at" });

            migrationBuilder.CreateIndex(
                name: "IX_application_ai_scores_created_by",
                schema: "erp",
                table: "application_ai_scores",
                column: "created_by");

            migrationBuilder.CreateIndex(
                name: "IX_document_attachments_created_by",
                schema: "erp",
                table: "document_attachments",
                column: "created_by");

            migrationBuilder.CreateIndex(
                name: "IX_document_attachments_owner_type_owner_id",
                schema: "erp",
                table: "document_attachments",
                columns: new[] { "owner_type", "owner_id" });

            // Same ledger protection as other immutable tables.
            foreach (var table in new[] { "document_attachments", "application_ai_scores" })
                migrationBuilder.Sql($"CREATE TRIGGER protect_posted_record BEFORE UPDATE OR DELETE ON erp.\"{table}\" FOR EACH ROW EXECUTE FUNCTION erp.reject_posted_change()");

            // B20c retention: CV files stay immutable except for one change, erasing the bytes of an application
            // that the retention job has already anonymized. Deletes and every other edit are still rejected.
            migrationBuilder.Sql("""
                CREATE FUNCTION erp.protect_application_file() RETURNS trigger
                LANGUAGE plpgsql SET search_path = pg_catalog AS $$
                BEGIN
                    IF TG_OP = 'UPDATE' AND octet_length(NEW.content) = 0
                       AND NEW.id = OLD.id AND NEW.application_id = OLD.application_id AND NEW.version = OLD.version
                       AND NEW.created_at = OLD.created_at AND NEW.created_by IS NOT DISTINCT FROM OLD.created_by
                       AND EXISTS (SELECT 1 FROM erp.job_applications a WHERE a.id = NEW.application_id AND a.anonymized_at IS NOT NULL) THEN
                        RETURN NEW;
                    END IF;
                    RAISE EXCEPTION 'Posted records are immutable' USING ERRCODE = '23514';
                END;
                $$;
                DROP TRIGGER protect_posted_record ON erp."application_files";
                CREATE TRIGGER protect_posted_record BEFORE UPDATE OR DELETE ON erp."application_files" FOR EACH ROW EXECUTE FUNCTION erp.protect_application_file();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DROP TRIGGER protect_posted_record ON erp."application_files";
                CREATE TRIGGER protect_posted_record BEFORE UPDATE OR DELETE ON erp."application_files" FOR EACH ROW EXECUTE FUNCTION erp.reject_posted_change();
                DROP FUNCTION erp.protect_application_file();
                """);

            migrationBuilder.DropTable(
                name: "application_ai_scores",
                schema: "erp");

            migrationBuilder.DropTable(
                name: "document_attachments",
                schema: "erp");

            migrationBuilder.DropColumn(
                name: "anonymized_at",
                schema: "erp",
                table: "job_applications");
        }
    }
}
