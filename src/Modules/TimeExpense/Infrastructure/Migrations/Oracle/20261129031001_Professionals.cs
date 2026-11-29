using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.TimeExpense.Infrastructure.Migrations.Oracle;

/// <inheritdoc />
public partial class Professionals : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "CATEGORY",
            columns: table => new
            {
                ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                CODE = table.Column<string>(type: "NVARCHAR2(10)", maxLength: 10, nullable: false),
                NAME = table.Column<string>(type: "NVARCHAR2(100)", maxLength: 100, nullable: false),
                ACTIVE = table.Column<bool>(type: "NUMBER(1)", nullable: false),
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
                table.PrimaryKey("PK_CATEGORY", x => x.ID);
            });

        migrationBuilder.CreateTable(
            name: "PROFESSIONAL",
            columns: table => new
            {
                ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                PERSON_ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                INITIALS = table.Column<string>(type: "NVARCHAR2(10)", maxLength: 10, nullable: false),
                DISPLAY_NAME = table.Column<string>(type: "NVARCHAR2(50)", maxLength: 50, nullable: true),
                BAR_NUMBER = table.Column<string>(type: "NVARCHAR2(20)", maxLength: 20, nullable: true),
                REVIEWER = table.Column<bool>(type: "NUMBER(1)", nullable: false),
                STARTED_ON = table.Column<string>(type: "NVARCHAR2(10)", nullable: false),
                LEFT_ON = table.Column<string>(type: "NVARCHAR2(10)", nullable: true),
                STATUS = table.Column<string>(type: "NVARCHAR2(20)", maxLength: 20, nullable: false),
                LOGIN = table.Column<string>(type: "NVARCHAR2(100)", maxLength: 100, nullable: true),
                NOTES = table.Column<string>(type: "NCLOB", maxLength: 10000, nullable: true),
                CUSTOM_FIELDS = table.Column<string>(type: "CLOB", nullable: false),
                LEGACY_SOURCE = table.Column<string>(type: "NVARCHAR2(60)", maxLength: 60, nullable: true),
                LEGACY_ID = table.Column<string>(type: "NVARCHAR2(100)", maxLength: 100, nullable: true),
                CREATED_BY = table.Column<string>(type: "NVARCHAR2(200)", maxLength: 200, nullable: false),
                CREATED_AT = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: false),
                UPDATED_BY = table.Column<string>(type: "NVARCHAR2(200)", maxLength: 200, nullable: false),
                UPDATED_AT = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: false),
                OPEN_DATA_ISSUES = table.Column<int>(type: "NUMBER(10)", nullable: false),
                VERSION = table.Column<int>(type: "NUMBER(10)", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_PROFESSIONAL", x => x.ID);
                table.CheckConstraint("CK_PROFESSIONAL_CUSTOM_FIELDS", "CUSTOM_FIELDS IS JSON");
                table.CheckConstraint("CK_PROFESSIONAL_STATUS", "STATUS IN ('Active', 'Inactive')");
            });

        migrationBuilder.CreateTable(
            name: "PROFESSIONAL_PERIOD",
            columns: table => new
            {
                ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                STARTS_ON = table.Column<string>(type: "NVARCHAR2(10)", nullable: false),
                CATEGORY_ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                PARTNER = table.Column<bool>(type: "NUMBER(1)", nullable: false),
                DAILY_HOURS = table.Column<decimal>(type: "DECIMAL(4,2)", precision: 4, scale: 2, nullable: false),
                PROFESSIONAL_ID = table.Column<Guid>(type: "RAW(16)", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_PROFESSIONAL_PERIOD", x => x.ID);
                table.CheckConstraint("CK_PROFESSIONAL_PERIOD_DAILY_HOURS", "DAILY_HOURS BETWEEN 0 AND 24");
                table.ForeignKey(
                    name: "FK_PROFESSIONAL_PERIOD_CATEGORY_CATEGORY_ID",
                    column: x => x.CATEGORY_ID,
                    principalTable: "CATEGORY",
                    principalColumn: "ID",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_PROFESSIONAL_PERIOD_PROFESSIONAL_PROFESSIONAL_ID",
                    column: x => x.PROFESSIONAL_ID,
                    principalTable: "PROFESSIONAL",
                    principalColumn: "ID",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "PROFESSIONAL_STATUS_CHANGE",
            columns: table => new
            {
                ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                PROFESSIONAL_ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                KIND = table.Column<string>(type: "NVARCHAR2(40)", maxLength: 40, nullable: false),
                REASON = table.Column<string>(type: "NVARCHAR2(2000)", maxLength: 2000, nullable: false),
                CHANGED_BY = table.Column<string>(type: "NVARCHAR2(200)", maxLength: 200, nullable: false),
                CHANGED_AT = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_PROFESSIONAL_STATUS_CHANGE", x => x.ID);
                table.CheckConstraint("CK_PROFESSIONAL_STATUS_CHANGE_KIND", "KIND IN ('Deactivated', 'Reactivated')");
                table.ForeignKey(
                    name: "FK_PROFESSIONAL_STATUS_CHANGE_PROFESSIONAL_PROFESSIONAL_ID",
                    column: x => x.PROFESSIONAL_ID,
                    principalTable: "PROFESSIONAL",
                    principalColumn: "ID",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "IX_CATEGORY_CODE",
            table: "CATEGORY",
            column: "CODE",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_CATEGORY_LEGACY_SOURCE_LEGACY_ID",
            table: "CATEGORY",
            columns: new[] { "LEGACY_SOURCE", "LEGACY_ID" },
            unique: true,
            filter: "\"LEGACY_SOURCE\" IS NOT NULL AND \"LEGACY_ID\" IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "IX_PROFESSIONAL_INITIALS",
            table: "PROFESSIONAL",
            column: "INITIALS",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_PROFESSIONAL_LEGACY_SOURCE_LEGACY_ID",
            table: "PROFESSIONAL",
            columns: new[] { "LEGACY_SOURCE", "LEGACY_ID" },
            unique: true,
            filter: "\"LEGACY_SOURCE\" IS NOT NULL AND \"LEGACY_ID\" IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "IX_PROFESSIONAL_LOGIN",
            table: "PROFESSIONAL",
            column: "LOGIN",
            unique: true,
            filter: "\"LOGIN\" IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "IX_PROFESSIONAL_PERSON_ID",
            table: "PROFESSIONAL",
            column: "PERSON_ID");

        migrationBuilder.CreateIndex(
            name: "IX_PROFESSIONAL_PERIOD_CATEGORY_ID",
            table: "PROFESSIONAL_PERIOD",
            column: "CATEGORY_ID");

        migrationBuilder.CreateIndex(
            name: "IX_PROFESSIONAL_PERIOD_PROFESSIONAL_ID_STARTS_ON",
            table: "PROFESSIONAL_PERIOD",
            columns: new[] { "PROFESSIONAL_ID", "STARTS_ON" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_PROFESSIONAL_STATUS_CHANGE_PROFESSIONAL_ID_CHANGED_AT",
            table: "PROFESSIONAL_STATUS_CHANGE",
            columns: new[] { "PROFESSIONAL_ID", "CHANGED_AT" });

        // A Professional is a role of a Person in Legal: a cross-module foreign key (ADR-0031, ADR-0033). Legal is migrated
        // first. Oracle has no ON DELETE RESTRICT clause: without ON DELETE, deleting a referenced Person is refused.
        migrationBuilder.Sql("ALTER TABLE PROFESSIONAL ADD CONSTRAINT FK_PROFESSIONAL_PERSON FOREIGN KEY (PERSON_ID) REFERENCES PERSON (ID)");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("ALTER TABLE PROFESSIONAL DROP CONSTRAINT FK_PROFESSIONAL_PERSON");

        migrationBuilder.DropTable(
            name: "PROFESSIONAL_PERIOD");

        migrationBuilder.DropTable(
            name: "PROFESSIONAL_STATUS_CHANGE");

        migrationBuilder.DropTable(
            name: "CATEGORY");

        migrationBuilder.DropTable(
            name: "PROFESSIONAL");
    }
}
