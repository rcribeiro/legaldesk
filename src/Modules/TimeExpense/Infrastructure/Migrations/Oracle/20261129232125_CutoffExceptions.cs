using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.TimeExpense.Infrastructure.Migrations.Oracle;

/// <inheritdoc />
public partial class CutoffExceptions : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "CUTOFF_UNLOCK",
            columns: table => new
            {
                ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                PROFESSIONAL_ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                FROM_DAY = table.Column<string>(type: "NVARCHAR2(10)", nullable: false),
                TO_DAY = table.Column<string>(type: "NVARCHAR2(10)", nullable: false),
                VALID_UNTIL = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: false),
                REASON = table.Column<string>(type: "NVARCHAR2(2000)", maxLength: 2000, nullable: false),
                CREATED_BY = table.Column<string>(type: "NVARCHAR2(200)", maxLength: 200, nullable: false),
                CREATED_AT = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: false),
                ENDED_BY = table.Column<string>(type: "NVARCHAR2(200)", maxLength: 200, nullable: true),
                ENDED_AT = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: true),
                LEGACY_SOURCE = table.Column<string>(type: "NVARCHAR2(60)", maxLength: 60, nullable: true),
                LEGACY_ID = table.Column<string>(type: "NVARCHAR2(100)", maxLength: 100, nullable: true),
                VERSION = table.Column<int>(type: "NUMBER(10)", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_CUTOFF_UNLOCK", x => x.ID);
                table.ForeignKey(
                    name: "FK_CUTOFF_UNLOCK_PROFESSIONAL_PROFESSIONAL_ID",
                    column: x => x.PROFESSIONAL_ID,
                    principalTable: "PROFESSIONAL",
                    principalColumn: "ID",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "RECLASSIFICATION_WINDOW",
            columns: table => new
            {
                ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                USER_LOGINS = table.Column<string>(type: "NCLOB", maxLength: 4000, nullable: false),
                CLIENT_ID = table.Column<Guid>(type: "RAW(16)", nullable: true),
                MATTER_ID = table.Column<Guid>(type: "RAW(16)", nullable: true),
                PROFESSIONAL_ID = table.Column<Guid>(type: "RAW(16)", nullable: true),
                FROM_DAY = table.Column<string>(type: "NVARCHAR2(10)", nullable: false),
                TO_DAY = table.Column<string>(type: "NVARCHAR2(10)", nullable: false),
                VALID_UNTIL = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: false),
                REASON = table.Column<string>(type: "NVARCHAR2(2000)", maxLength: 2000, nullable: false),
                CREATED_BY = table.Column<string>(type: "NVARCHAR2(200)", maxLength: 200, nullable: false),
                CREATED_AT = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: false),
                ENDED_BY = table.Column<string>(type: "NVARCHAR2(200)", maxLength: 200, nullable: true),
                ENDED_AT = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: true),
                LEGACY_SOURCE = table.Column<string>(type: "NVARCHAR2(60)", maxLength: 60, nullable: true),
                LEGACY_ID = table.Column<string>(type: "NVARCHAR2(100)", maxLength: 100, nullable: true),
                VERSION = table.Column<int>(type: "NUMBER(10)", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_RECLASSIFICATION_WINDOW", x => x.ID);
                table.ForeignKey(
                    name: "FK_RECLASSIFICATION_WINDOW_PROFESSIONAL_PROFESSIONAL_ID",
                    column: x => x.PROFESSIONAL_ID,
                    principalTable: "PROFESSIONAL",
                    principalColumn: "ID",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "IX_CUTOFF_UNLOCK_LEGACY_SOURCE_LEGACY_ID",
            table: "CUTOFF_UNLOCK",
            columns: new[] { "LEGACY_SOURCE", "LEGACY_ID" },
            unique: true,
            filter: "\"LEGACY_SOURCE\" IS NOT NULL AND \"LEGACY_ID\" IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "IX_CUTOFF_UNLOCK_PROFESSIONAL_ID_UNTIL",
            table: "CUTOFF_UNLOCK",
            columns: new[] { "PROFESSIONAL_ID", "VALID_UNTIL" });

        migrationBuilder.CreateIndex(
            name: "IX_RECLASSIFICATION_WINDOW_LEGACY_SOURCE_LEGACY_ID",
            table: "RECLASSIFICATION_WINDOW",
            columns: new[] { "LEGACY_SOURCE", "LEGACY_ID" },
            unique: true,
            filter: "\"LEGACY_SOURCE\" IS NOT NULL AND \"LEGACY_ID\" IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "IX_RECLASSIFICATION_WINDOW_PROFESSIONAL_ID",
            table: "RECLASSIFICATION_WINDOW",
            column: "PROFESSIONAL_ID");

        migrationBuilder.CreateIndex(
            name: "IX_RECLASSIFICATION_WINDOW_UNTIL",
            table: "RECLASSIFICATION_WINDOW",
            column: "VALID_UNTIL");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "CUTOFF_UNLOCK");

        migrationBuilder.DropTable(
            name: "RECLASSIFICATION_WINDOW");
    }
}
