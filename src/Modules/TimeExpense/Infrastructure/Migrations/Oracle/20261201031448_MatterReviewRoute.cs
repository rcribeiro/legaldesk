using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.TimeExpense.Infrastructure.Migrations.Oracle;

/// <inheritdoc />
public partial class MatterReviewRoute : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "MATTER_REVIEW_ROUTE",
            columns: table => new
            {
                PROFESSIONAL_ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                MATTER_ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                ROLE = table.Column<string>(type: "NVARCHAR2(20)", maxLength: 20, nullable: false),
                MATTER_CODE = table.Column<string>(type: "NVARCHAR2(120)", maxLength: 120, nullable: false),
                CLIENT_ID = table.Column<Guid>(type: "RAW(16)", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_MATTER_REVIEW_ROUTE", x => new { x.PROFESSIONAL_ID, x.MATTER_ID, x.ROLE });
                table.CheckConstraint("CK_MATTER_REVIEW_ROUTE_ROLE", "ROLE IN ('Responsible', 'Reviewer', 'Other')");
                table.ForeignKey(
                    name: "FK_MATTER_REVIEW_ROUTE_PROFESSIONAL_PROFESSIONAL_ID",
                    column: x => x.PROFESSIONAL_ID,
                    principalTable: "PROFESSIONAL",
                    principalColumn: "ID",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "IX_MATTER_REVIEW_ROUTE_MATTER_ID",
            table: "MATTER_REVIEW_ROUTE",
            column: "MATTER_ID");

        migrationBuilder.CreateIndex(
            name: "IX_MATTER_REVIEW_ROUTE_PROFESSIONAL_ID_MATTER_CODE_MATTER_ID",
            table: "MATTER_REVIEW_ROUTE",
            columns: new[] { "PROFESSIONAL_ID", "MATTER_CODE", "MATTER_ID" });
        // matter_id references Legal's matter: a cross-module foreign key written as SQL (ADR-0031).
        migrationBuilder.Sql("ALTER TABLE MATTER_REVIEW_ROUTE ADD CONSTRAINT FK_MATTER_REVIEW_ROUTE_MATTER FOREIGN KEY (MATTER_ID) REFERENCES MATTER (ID)");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "MATTER_REVIEW_ROUTE");
    }
}
