using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SmartCareer.Web.Migrations
{
    /// <inheritdoc />
    public partial class FixAssessmentAttemptKeysAndHistory : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Earlier EF relationships populated the nullable shadow FK instead of the key.
            // Only repair empty keys with a known parent. Fail atomically on ambiguous data.
            foreach (var table in new[] { "AssessmentAnswer", "AssessmentScore" })
            {
                migrationBuilder.Sql($"""
                    IF EXISTS (SELECT 1 FROM [{table}]
                        WHERE ([AttemptId] = '00000000-0000-0000-0000-000000000000' AND [AssessmentAttemptId] IS NULL)
                        OR ([AttemptId] <> '00000000-0000-0000-0000-000000000000'
                            AND [AssessmentAttemptId] IS NOT NULL AND [AttemptId] <> [AssessmentAttemptId]))
                        THROW 51000, 'Assessment parent links require manual review.', 1;
                    UPDATE [{table}] SET [AttemptId] = [AssessmentAttemptId]
                    WHERE [AttemptId] = '00000000-0000-0000-0000-000000000000';
                    """);
            }

            migrationBuilder.DropIndex(
                name: "IX_AssessmentAttempts_UserId",
                table: "AssessmentAttempts");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "SupersededAt",
                table: "AssessmentAttempts",
                type: "datetimeoffset",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_AssessmentAttempts_UserId",
                table: "AssessmentAttempts",
                column: "UserId",
                unique: true,
                filter: "[SubmittedAt] IS NULL AND [SupersededAt] IS NULL");

            migrationBuilder.AddForeignKey(
                name: "FK_AssessmentAnswer_AssessmentAttempts_AttemptId",
                table: "AssessmentAnswer",
                column: "AttemptId",
                principalTable: "AssessmentAttempts",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_AssessmentScore_AssessmentAttempts_AttemptId",
                table: "AssessmentScore",
                column: "AttemptId",
                principalTable: "AssessmentAttempts",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                IF EXISTS (SELECT 1 FROM [AssessmentAttempts] WHERE [SupersededAt] IS NOT NULL)
                    THROW 51000, 'Cannot remove superseded assessment history.', 1;
                """);
            // Keep repaired keys and populate the original links for older application versions.
            migrationBuilder.Sql("""
                UPDATE [AssessmentAnswer] SET [AssessmentAttemptId] = [AttemptId] WHERE [AssessmentAttemptId] IS NULL;
                UPDATE [AssessmentScore] SET [AssessmentAttemptId] = [AttemptId] WHERE [AssessmentAttemptId] IS NULL;
                """);

            migrationBuilder.DropForeignKey(
                name: "FK_AssessmentAnswer_AssessmentAttempts_AttemptId",
                table: "AssessmentAnswer");

            migrationBuilder.DropForeignKey(
                name: "FK_AssessmentScore_AssessmentAttempts_AttemptId",
                table: "AssessmentScore");

            migrationBuilder.DropIndex(
                name: "IX_AssessmentAttempts_UserId",
                table: "AssessmentAttempts");

            migrationBuilder.DropColumn(
                name: "SupersededAt",
                table: "AssessmentAttempts");

            migrationBuilder.CreateIndex(
                name: "IX_AssessmentAttempts_UserId",
                table: "AssessmentAttempts",
                column: "UserId",
                unique: true,
                filter: "[SubmittedAt] IS NULL");
        }
    }
}
