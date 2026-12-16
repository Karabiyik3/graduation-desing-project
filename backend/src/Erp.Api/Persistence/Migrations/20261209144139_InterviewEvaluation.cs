using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Erp.Api.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class InterviewEvaluation : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // anonymized_at is added by 20261128141719_AiDocumentsRecruitment (merged from yusuf/page-assistant).
            migrationBuilder.AddColumn<string>(
                name: "interview_note",
                schema: "erp",
                table: "job_applications",
                type: "character varying(160)",
                maxLength: 160,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "interview_score",
                schema: "erp",
                table: "job_applications",
                type: "integer",
                nullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "ck_job_applications_interview_score",
                schema: "erp",
                table: "job_applications",
                sql: "interview_score IS NULL OR interview_score BETWEEN 1 AND 5");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_job_applications_interview_score",
                schema: "erp",
                table: "job_applications");

            migrationBuilder.DropColumn(
                name: "interview_note",
                schema: "erp",
                table: "job_applications");

            migrationBuilder.DropColumn(
                name: "interview_score",
                schema: "erp",
                table: "job_applications");
        }
    }
}
