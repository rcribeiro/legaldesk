using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.Legal.Infrastructure.Migrations.Oracle;

/// <inheritdoc />
public partial class ReferenceLists : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "CLIENT_GROUP",
            columns: table => new
            {
                ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                CODE = table.Column<string>(type: "NVARCHAR2(50)", maxLength: 50, nullable: true),
                NAME = table.Column<string>(type: "NVARCHAR2(100)", maxLength: 100, nullable: false),
                NAME_SEARCH = table.Column<string>(type: "NVARCHAR2(100)", maxLength: 100, nullable: false),
                NAME_EN = table.Column<string>(type: "NVARCHAR2(100)", maxLength: 100, nullable: true),
                NAME_ES = table.Column<string>(type: "NVARCHAR2(100)", maxLength: 100, nullable: true),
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
                table.PrimaryKey("PK_CLIENT_GROUP", x => x.ID);
            });

        migrationBuilder.CreateTable(
            name: "OFFICE",
            columns: table => new
            {
                ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                CODE = table.Column<string>(type: "NVARCHAR2(50)", maxLength: 50, nullable: true),
                NAME = table.Column<string>(type: "NVARCHAR2(100)", maxLength: 100, nullable: false),
                NAME_SEARCH = table.Column<string>(type: "NVARCHAR2(100)", maxLength: 100, nullable: false),
                NAME_EN = table.Column<string>(type: "NVARCHAR2(100)", maxLength: 100, nullable: true),
                NAME_ES = table.Column<string>(type: "NVARCHAR2(100)", maxLength: 100, nullable: true),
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
                table.PrimaryKey("PK_OFFICE", x => x.ID);
            });

        migrationBuilder.CreateTable(
            name: "PRACTICE_AREA",
            columns: table => new
            {
                ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                CODE = table.Column<string>(type: "NVARCHAR2(50)", maxLength: 50, nullable: true),
                NAME = table.Column<string>(type: "NVARCHAR2(100)", maxLength: 100, nullable: false),
                NAME_SEARCH = table.Column<string>(type: "NVARCHAR2(100)", maxLength: 100, nullable: false),
                NAME_EN = table.Column<string>(type: "NVARCHAR2(100)", maxLength: 100, nullable: true),
                NAME_ES = table.Column<string>(type: "NVARCHAR2(100)", maxLength: 100, nullable: true),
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
                table.PrimaryKey("PK_PRACTICE_AREA", x => x.ID);
            });

        migrationBuilder.CreateTable(
            name: "PRACTICE_GROUP",
            columns: table => new
            {
                ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                CODE = table.Column<string>(type: "NVARCHAR2(50)", maxLength: 50, nullable: true),
                NAME = table.Column<string>(type: "NVARCHAR2(100)", maxLength: 100, nullable: false),
                NAME_SEARCH = table.Column<string>(type: "NVARCHAR2(100)", maxLength: 100, nullable: false),
                NAME_EN = table.Column<string>(type: "NVARCHAR2(100)", maxLength: 100, nullable: true),
                NAME_ES = table.Column<string>(type: "NVARCHAR2(100)", maxLength: 100, nullable: true),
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
                table.PrimaryKey("PK_PRACTICE_GROUP", x => x.ID);
            });

        migrationBuilder.CreateTable(
            name: "PRACTICE_SUBAREA",
            columns: table => new
            {
                ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                PRACTICE_AREA_ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                CODE = table.Column<string>(type: "NVARCHAR2(50)", maxLength: 50, nullable: true),
                NAME = table.Column<string>(type: "NVARCHAR2(100)", maxLength: 100, nullable: false),
                NAME_SEARCH = table.Column<string>(type: "NVARCHAR2(100)", maxLength: 100, nullable: false),
                NAME_EN = table.Column<string>(type: "NVARCHAR2(100)", maxLength: 100, nullable: true),
                NAME_ES = table.Column<string>(type: "NVARCHAR2(100)", maxLength: 100, nullable: true),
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
                table.PrimaryKey("PK_PRACTICE_SUBAREA", x => x.ID);
                table.ForeignKey(
                    name: "FK_PRACTICE_SUBAREA_PRACTICE_AREA_PRACTICE_AREA_ID",
                    column: x => x.PRACTICE_AREA_ID,
                    principalTable: "PRACTICE_AREA",
                    principalColumn: "ID",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "IX_CLIENT_GROUP_CODE",
            table: "CLIENT_GROUP",
            column: "CODE");

        migrationBuilder.CreateIndex(
            name: "IX_CLIENT_GROUP_LEGACY_SOURCE_LEGACY_ID",
            table: "CLIENT_GROUP",
            columns: new[] { "LEGACY_SOURCE", "LEGACY_ID" },
            unique: true,
            filter: "\"LEGACY_SOURCE\" IS NOT NULL AND \"LEGACY_ID\" IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "IX_CLIENT_GROUP_NAME_SEARCH",
            table: "CLIENT_GROUP",
            column: "NAME_SEARCH");

        migrationBuilder.CreateIndex(
            name: "IX_OFFICE_CODE",
            table: "OFFICE",
            column: "CODE");

        migrationBuilder.CreateIndex(
            name: "IX_OFFICE_LEGACY_SOURCE_LEGACY_ID",
            table: "OFFICE",
            columns: new[] { "LEGACY_SOURCE", "LEGACY_ID" },
            unique: true,
            filter: "\"LEGACY_SOURCE\" IS NOT NULL AND \"LEGACY_ID\" IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "IX_OFFICE_NAME_SEARCH",
            table: "OFFICE",
            column: "NAME_SEARCH");

        migrationBuilder.CreateIndex(
            name: "IX_PRACTICE_AREA_CODE",
            table: "PRACTICE_AREA",
            column: "CODE");

        migrationBuilder.CreateIndex(
            name: "IX_PRACTICE_AREA_LEGACY_SOURCE_LEGACY_ID",
            table: "PRACTICE_AREA",
            columns: new[] { "LEGACY_SOURCE", "LEGACY_ID" },
            unique: true,
            filter: "\"LEGACY_SOURCE\" IS NOT NULL AND \"LEGACY_ID\" IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "IX_PRACTICE_AREA_NAME_SEARCH",
            table: "PRACTICE_AREA",
            column: "NAME_SEARCH");

        migrationBuilder.CreateIndex(
            name: "IX_PRACTICE_GROUP_CODE",
            table: "PRACTICE_GROUP",
            column: "CODE");

        migrationBuilder.CreateIndex(
            name: "IX_PRACTICE_GROUP_LEGACY_SOURCE_LEGACY_ID",
            table: "PRACTICE_GROUP",
            columns: new[] { "LEGACY_SOURCE", "LEGACY_ID" },
            unique: true,
            filter: "\"LEGACY_SOURCE\" IS NOT NULL AND \"LEGACY_ID\" IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "IX_PRACTICE_GROUP_NAME_SEARCH",
            table: "PRACTICE_GROUP",
            column: "NAME_SEARCH");

        migrationBuilder.CreateIndex(
            name: "IX_PRACTICE_SUBAREA_CODE",
            table: "PRACTICE_SUBAREA",
            column: "CODE");

        migrationBuilder.CreateIndex(
            name: "IX_PRACTICE_SUBAREA_LEGACY_SOURCE_LEGACY_ID",
            table: "PRACTICE_SUBAREA",
            columns: new[] { "LEGACY_SOURCE", "LEGACY_ID" },
            unique: true,
            filter: "\"LEGACY_SOURCE\" IS NOT NULL AND \"LEGACY_ID\" IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "IX_PRACTICE_SUBAREA_NAME_SEARCH",
            table: "PRACTICE_SUBAREA",
            column: "NAME_SEARCH");

        migrationBuilder.CreateIndex(
            name: "IX_PRACTICE_SUBAREA_PRACTICE_AREA_ID_NAME_SEARCH",
            table: "PRACTICE_SUBAREA",
            columns: new[] { "PRACTICE_AREA_ID", "NAME_SEARCH" });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        // Time & Expense's foreign keys to these tables (Professional Periods), guarded so either rollback order works.
        migrationBuilder.Sql("BEGIN EXECUTE IMMEDIATE 'ALTER TABLE PROFESSIONAL_PERIOD DROP CONSTRAINT FK_PROFESSIONAL_PERIOD_OFFICE'; EXCEPTION WHEN OTHERS THEN IF SQLCODE != -2443 THEN RAISE; END IF; END;");
        migrationBuilder.Sql("BEGIN EXECUTE IMMEDIATE 'ALTER TABLE PROFESSIONAL_PERIOD DROP CONSTRAINT FK_PROFESSIONAL_PERIOD_PRACTICE_GROUP'; EXCEPTION WHEN OTHERS THEN IF SQLCODE != -2443 THEN RAISE; END IF; END;");

        migrationBuilder.DropTable(
            name: "CLIENT_GROUP");

        migrationBuilder.DropTable(
            name: "OFFICE");

        migrationBuilder.DropTable(
            name: "PRACTICE_GROUP");

        migrationBuilder.DropTable(
            name: "PRACTICE_SUBAREA");

        migrationBuilder.DropTable(
            name: "PRACTICE_AREA");
    }
}
