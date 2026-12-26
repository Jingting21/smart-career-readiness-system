using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SmartCareer.Web.Migrations
{
    /// <inheritdoc />
    public partial class AddCareerInterests : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "CareerInterests",
                columns: table => new
                {
                    CareerId = table.Column<int>(type: "int", nullable: false),
                    ElementId = table.Column<string>(type: "nvarchar(7)", maxLength: 7, nullable: false),
                    Value = table.Column<decimal>(type: "decimal(3,2)", precision: 3, scale: 2, nullable: false),
                    SourceVersion = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CareerInterests", x => new { x.CareerId, x.ElementId });
                    table.CheckConstraint("CK_CareerInterests_ElementId", "[ElementId] IN ('1.B.1.a','1.B.1.b','1.B.1.c','1.B.1.d','1.B.1.e','1.B.1.f')");
                    table.CheckConstraint("CK_CareerInterests_Value", "[Value] BETWEEN 1 AND 7");
                    table.ForeignKey(
                        name: "FK_CareerInterests_Careers_CareerId",
                        column: x => x.CareerId,
                        principalTable: "Careers",
                        principalColumn: "CareerId",
                        onDelete: ReferentialAction.Restrict);
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "CareerInterests");
        }
    }
}
