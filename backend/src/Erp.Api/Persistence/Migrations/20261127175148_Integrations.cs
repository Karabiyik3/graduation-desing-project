using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Erp.Api.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Integrations : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "interview_end",
                schema: "erp",
                table: "job_applications",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "interview_location",
                schema: "erp",
                table: "job_applications",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "interview_start",
                schema: "erp",
                table: "job_applications",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "meeting_url",
                schema: "erp",
                table: "job_applications",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "outbox_messages",
                schema: "erp",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    channel = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    topic = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    recipient_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    recipient_capability = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: true),
                    recipient_email = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: true),
                    subject = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    body = table.Column<string>(type: "text", nullable: false),
                    link = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    attachment_name = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: true),
                    attachment = table.Column<string>(type: "text", nullable: true),
                    status = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    attempts = table.Column<int>(type: "integer", nullable: false),
                    next_attempt_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    sent_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    last_error = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    version = table.Column<long>(type: "bigint", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_outbox_messages", x => x.id);
                    table.CheckConstraint("ck_outbox_messages_values", "channel IN ('Email','Webhook','GoogleCalendar') AND status IN ('Pending','Sent','Failed','Skipped') AND attempts >= 0 AND length(body) <= 50000");
                    table.ForeignKey(
                        name: "FK_outbox_messages_app_users_created_by",
                        column: x => x.created_by,
                        principalSchema: "erp",
                        principalTable: "app_users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_outbox_messages_app_users_recipient_user_id",
                        column: x => x.recipient_user_id,
                        principalSchema: "erp",
                        principalTable: "app_users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_outbox_messages_created_by",
                schema: "erp",
                table: "outbox_messages",
                column: "created_by");

            migrationBuilder.CreateIndex(
                name: "IX_outbox_messages_recipient_user_id",
                schema: "erp",
                table: "outbox_messages",
                column: "recipient_user_id");

            migrationBuilder.CreateIndex(
                name: "IX_outbox_messages_status_next_attempt_at",
                schema: "erp",
                table: "outbox_messages",
                columns: new[] { "status", "next_attempt_at" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "outbox_messages",
                schema: "erp");

            migrationBuilder.DropColumn(
                name: "interview_end",
                schema: "erp",
                table: "job_applications");

            migrationBuilder.DropColumn(
                name: "interview_location",
                schema: "erp",
                table: "job_applications");

            migrationBuilder.DropColumn(
                name: "interview_start",
                schema: "erp",
                table: "job_applications");

            migrationBuilder.DropColumn(
                name: "meeting_url",
                schema: "erp",
                table: "job_applications");
        }
    }
}
