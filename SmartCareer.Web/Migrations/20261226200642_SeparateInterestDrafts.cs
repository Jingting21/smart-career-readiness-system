using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SmartCareer.Web.Migrations
{
    /// <inheritdoc />
    public partial class SeparateInterestDrafts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_AssessmentAttempts_UserId",
                table: "AssessmentAttempts");

            migrationBuilder.AddColumn<bool>(
                name: "IsInterest",
                table: "AssessmentAttempts",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateIndex(
                name: "IX_AssessmentAttempts_UserId_IsInterest",
                table: "AssessmentAttempts",
                columns: new[] { "UserId", "IsInterest" },
                unique: true,
                filter: "[SubmittedAt] IS NULL AND [SupersededAt] IS NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_AssessmentAttempts_UserId_IsInterest",
                table: "AssessmentAttempts");

            migrationBuilder.DropColumn(
                name: "IsInterest",
                table: "AssessmentAttempts");

            migrationBuilder.CreateIndex(
                name: "IX_AssessmentAttempts_UserId",
                table: "AssessmentAttempts",
                column: "UserId",
                unique: true,
                filter: "[SubmittedAt] IS NULL AND [SupersededAt] IS NULL");
        }
    }
}
