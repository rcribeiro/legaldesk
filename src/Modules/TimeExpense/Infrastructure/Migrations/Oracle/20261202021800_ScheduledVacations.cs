using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.TimeExpense.Infrastructure.Migrations.Oracle;

/// <inheritdoc />
public partial class ScheduledVacations : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<Guid>(
            name: "SCHEDULED_VACATION_ID",
            table: "TIME_ENTRY",
            type: "RAW(16)",
            nullable: true);

        migrationBuilder.CreateTable(
            name: "SCHEDULED_VACATION",
            columns: table => new
            {
                ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                PROFESSIONAL_ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                FROM_DAY = table.Column<string>(type: "NVARCHAR2(10)", nullable: false),
                TO_DAY = table.Column<string>(type: "NVARCHAR2(10)", nullable: false),
                DAILY_MINUTES = table.Column<int>(type: "NUMBER(10)", nullable: true),
                MATTER_ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                ACTIVITY_TYPE_ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                NARRATIVE = table.Column<string>(type: "NCLOB", maxLength: 4000, nullable: false),
                NOTE = table.Column<string>(type: "NVARCHAR2(2000)", maxLength: 2000, nullable: true),
                CANCELED = table.Column<bool>(type: "NUMBER(1)", nullable: false),
                LEGACY_SOURCE = table.Column<string>(type: "NVARCHAR2(60)", maxLength: 60, nullable: true),
                LEGACY_ID = table.Column<string>(type: "NVARCHAR2(100)", maxLength: 100, nullable: true),
                CREATED_BY = table.Column<string>(type: "NVARCHAR2(200)", maxLength: 200, nullable: false),
                CREATED_AT = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: false),
                UPDATED_BY = table.Column<string>(type: "NVARCHAR2(200)", maxLength: 200, nullable: false),
                UPDATED_AT = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: false),
                VERSION = table.Column<int>(type: "NUMBER(10)", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_SCHEDULED_VACATION", x => x.ID);
                table.CheckConstraint("CK_SCHEDULED_VACATION_DAILY_MINUTES", "DAILY_MINUTES BETWEEN 1 AND 1440");
                table.ForeignKey(
                    name: "FK_SCHEDULED_VACATION_ACTIVITY_TYPE_ACTIVITY_TYPE_ID",
                    column: x => x.ACTIVITY_TYPE_ID,
                    principalTable: "ACTIVITY_TYPE",
                    principalColumn: "ID",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_SCHEDULED_VACATION_PROFESSIONAL_PROFESSIONAL_ID",
                    column: x => x.PROFESSIONAL_ID,
                    principalTable: "PROFESSIONAL",
                    principalColumn: "ID",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "SCHEDULED_VACATION_DAY",
            columns: table => new
            {
                VACATION_ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                MADE_ON = table.Column<string>(type: "NVARCHAR2(10)", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_SCHEDULED_VACATION_DAY", x => new { x.VACATION_ID, x.MADE_ON });
                table.ForeignKey(
                    name: "FK_SCHEDULED_VACATION_DAY_SCHEDULED_VACATION_VACATION_ID",
                    column: x => x.VACATION_ID,
                    principalTable: "SCHEDULED_VACATION",
                    principalColumn: "ID",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_TIME_ENTRY_SCHEDULED_VACATION_ID",
            table: "TIME_ENTRY",
            column: "SCHEDULED_VACATION_ID");

        migrationBuilder.CreateIndex(
            name: "IX_SCHEDULED_VACATION_ACTIVITY_TYPE_ID",
            table: "SCHEDULED_VACATION",
            column: "ACTIVITY_TYPE_ID");

        migrationBuilder.CreateIndex(
            name: "IX_SCHEDULED_VACATION_LEGACY_SOURCE_LEGACY_ID",
            table: "SCHEDULED_VACATION",
            columns: new[] { "LEGACY_SOURCE", "LEGACY_ID" },
            unique: true,
            filter: "\"LEGACY_SOURCE\" IS NOT NULL AND \"LEGACY_ID\" IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "IX_SCHEDULED_VACATION_PROFESSIONAL_ID_FROM_DAY",
            table: "SCHEDULED_VACATION",
            columns: new[] { "PROFESSIONAL_ID", "FROM_DAY" });

        // Legal's matter, registered earlier (ADR-0031).
        migrationBuilder.Sql("ALTER TABLE SCHEDULED_VACATION ADD CONSTRAINT FK_SCHEDULED_VACATION_MATTER FOREIGN KEY (MATTER_ID) REFERENCES MATTER (ID)");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("ALTER TABLE SCHEDULED_VACATION DROP CONSTRAINT FK_SCHEDULED_VACATION_MATTER");

        migrationBuilder.DropTable(
            name: "SCHEDULED_VACATION_DAY");

        migrationBuilder.DropTable(
            name: "SCHEDULED_VACATION");

        migrationBuilder.DropIndex(
            name: "IX_TIME_ENTRY_SCHEDULED_VACATION_ID",
            table: "TIME_ENTRY");

        migrationBuilder.DropColumn(
            name: "SCHEDULED_VACATION_ID",
            table: "TIME_ENTRY");
    }
}
