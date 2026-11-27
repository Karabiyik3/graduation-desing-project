using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace YusufErp.Api.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AiProposals : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ai_proposals",
                schema: "erp",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    owner_id = table.Column<Guid>(type: "uuid", nullable: false),
                    action = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    payload = table.Column<string>(type: "text", nullable: false),
                    payload_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    status = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    result_id = table.Column<Guid>(type: "uuid", nullable: true),
                    decided_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    version = table.Column<long>(type: "bigint", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ai_proposals", x => x.id);
                    table.CheckConstraint("ck_ai_proposals_values", "action IN ('CreatePurchaseDraft', 'RequestOwnLeave') AND status IN ('Pending', 'Executed', 'Rejected') AND (status = 'Executed') = (result_id IS NOT NULL) AND (status = 'Pending') = (decided_at IS NULL) AND length(payload) <= 20000");
                    table.ForeignKey(
                        name: "FK_ai_proposals_app_users_created_by",
                        column: x => x.created_by,
                        principalSchema: "erp",
                        principalTable: "app_users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ai_proposals_app_users_owner_id",
                        column: x => x.owner_id,
                        principalSchema: "erp",
                        principalTable: "app_users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ai_proposals_created_by",
                schema: "erp",
                table: "ai_proposals",
                column: "created_by");

            migrationBuilder.CreateIndex(
                name: "IX_ai_proposals_owner_id_status_expires_at",
                schema: "erp",
                table: "ai_proposals",
                columns: new[] { "owner_id", "status", "expires_at" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ai_proposals",
                schema: "erp");
        }
    }
}
