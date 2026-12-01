using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.Legal.Infrastructure.Migrations.Oracle;

/// <inheritdoc />
public partial class OtherReviewers : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "MATTER_REVIEWER",
            columns: table => new
            {
                MATTER_ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                PROFESSIONAL_ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                ADDED_BY = table.Column<string>(type: "NVARCHAR2(200)", maxLength: 200, nullable: false),
                ADDED_AT = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: false),
                LEGACY_SOURCE = table.Column<string>(type: "NVARCHAR2(60)", maxLength: 60, nullable: true),
                LEGACY_ID = table.Column<string>(type: "NVARCHAR2(100)", maxLength: 100, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_MATTER_REVIEWER", x => new { x.MATTER_ID, x.PROFESSIONAL_ID });
                table.ForeignKey(
                    name: "FK_MATTER_REVIEWER_MATTER_MATTER_ID",
                    column: x => x.MATTER_ID,
                    principalTable: "MATTER",
                    principalColumn: "ID",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_MATTER_REVIEWER_PROFESSIONAL_ID1",
            table: "MATTER_REVIEWER",
            column: "PROFESSIONAL_ID");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "MATTER_REVIEWER");
    }
}
