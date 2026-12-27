using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SmartCareer.Web.Migrations
{
    /// <inheritdoc />
    public partial class UnifiedAssessmentJourneys : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_AssessmentAttempts_UserId_IsInterest",
                table: "AssessmentAttempts");

            migrationBuilder.AddColumn<bool>(
                name: "IsJourneyActive",
                table: "AssessmentAttempts",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<Guid>(
                name: "JourneyId",
                table: "AssessmentAttempts",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_AssessmentAttempts_JourneyId_IsInterest",
                table: "AssessmentAttempts",
                columns: new[] { "JourneyId", "IsInterest" },
                unique: true,
                filter: "[JourneyId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_AssessmentAttempts_UserId",
                table: "AssessmentAttempts",
                column: "UserId",
                unique: true,
                filter: "[IsJourneyActive] = 1");

            migrationBuilder.CreateIndex(
                name: "IX_AssessmentAttempts_UserId_IsInterest",
                table: "AssessmentAttempts",
                columns: new[] { "UserId", "IsInterest" },
                unique: true,
                filter: "[JourneyId] IS NULL AND [SubmittedAt] IS NULL AND [SupersededAt] IS NULL");

            migrationBuilder.AddCheckConstraint(
                name: "CK_AssessmentAttempts_Journey",
                table: "AssessmentAttempts",
                sql: "[IsJourneyActive] = 0 OR ([JourneyId] IS NOT NULL AND [IsInterest] = 1 AND [SupersededAt] IS NULL)");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_AssessmentAttempts_JourneyId_IsInterest",
                table: "AssessmentAttempts");

            migrationBuilder.DropIndex(
                name: "IX_AssessmentAttempts_UserId",
                table: "AssessmentAttempts");

            migrationBuilder.DropIndex(
                name: "IX_AssessmentAttempts_UserId_IsInterest",
                table: "AssessmentAttempts");

            migrationBuilder.DropCheckConstraint(
                name: "CK_AssessmentAttempts_Journey",
                table: "AssessmentAttempts");

            migrationBuilder.DropColumn(
                name: "IsJourneyActive",
                table: "AssessmentAttempts");

            migrationBuilder.DropColumn(
                name: "JourneyId",
                table: "AssessmentAttempts");

            migrationBuilder.CreateIndex(
                name: "IX_AssessmentAttempts_UserId_IsInterest",
                table: "AssessmentAttempts",
                columns: new[] { "UserId", "IsInterest" },
                unique: true,
                filter: "[SubmittedAt] IS NULL AND [SupersededAt] IS NULL");
        }
    }
}
