using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.Billing.Infrastructure.Migrations.Oracle;

/// <inheritdoc />
public partial class RateTables : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "RATE_CHANGE",
            columns: table => new
            {
                ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                SUBJECT = table.Column<string>(type: "NVARCHAR2(30)", maxLength: 30, nullable: false),
                SUBJECT_ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                KIND = table.Column<string>(type: "NVARCHAR2(30)", maxLength: 30, nullable: false),
                CHANGE_MONTH = table.Column<string>(type: "NVARCHAR2(10)", nullable: true),
                DETAIL = table.Column<string>(type: "NCLOB", maxLength: 4000, nullable: true),
                CHANGED_BY = table.Column<string>(type: "NVARCHAR2(200)", maxLength: 200, nullable: false),
                CHANGED_AT = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_RATE_CHANGE", x => x.ID);
                table.CheckConstraint("CK_RATE_CHANGE_KIND", "KIND IN ('Created', 'Updated', 'VersionSaved', 'VersionRemoved', 'Removed')");
                table.CheckConstraint("CK_RATE_CHANGE_SUBJECT", "SUBJECT IN ('RateTable', 'MatterRateTerms', 'ClientRateDefault')");
            });

        migrationBuilder.CreateTable(
            name: "RATE_TABLE",
            columns: table => new
            {
                ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                CODE = table.Column<string>(type: "NVARCHAR2(10)", maxLength: 10, nullable: false),
                NAME = table.Column<string>(type: "NVARCHAR2(100)", maxLength: 100, nullable: false),
                NAME_SEARCH = table.Column<string>(type: "NVARCHAR2(100)", maxLength: 100, nullable: true),
                CURRENCY = table.Column<string>(type: "NVARCHAR2(3)", maxLength: 3, nullable: false),
                ACTIVE = table.Column<bool>(type: "NUMBER(1)", nullable: false),
                LATEST_VERSION_FROM = table.Column<string>(type: "NVARCHAR2(10)", nullable: false),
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
                table.PrimaryKey("PK_RATE_TABLE", x => x.ID);
            });

        migrationBuilder.CreateTable(
            name: "CLIENT_RATE_DEFAULT",
            columns: table => new
            {
                CLIENT_ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                RATE_TABLE_ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                UPDATED_BY = table.Column<string>(type: "NVARCHAR2(200)", maxLength: 200, nullable: false),
                UPDATED_AT = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: false),
                VERSION = table.Column<int>(type: "NUMBER(10)", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_CLIENT_RATE_DEFAULT", x => x.CLIENT_ID);
                table.ForeignKey(
                    name: "FK_CLIENT_RATE_DEFAULT_RATE_TABLE_RATE_TABLE_ID",
                    column: x => x.RATE_TABLE_ID,
                    principalTable: "RATE_TABLE",
                    principalColumn: "ID",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "MATTER_RATE_TERMS",
            columns: table => new
            {
                ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                MATTER_ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                EFFECTIVE_FROM = table.Column<string>(type: "NVARCHAR2(10)", nullable: false),
                RATE_TABLE_ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                HOURLY_TARIFF = table.Column<string>(type: "NVARCHAR2(20)", maxLength: 20, nullable: false),
                TARIFF_AMOUNT = table.Column<decimal>(type: "DECIMAL(18,4)", precision: 18, scale: 4, nullable: true),
                INHERIT_PARENT_RULES = table.Column<bool>(type: "NUMBER(1)", nullable: false),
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
                table.PrimaryKey("PK_MATTER_RATE_TERMS", x => x.ID);
                table.CheckConstraint("CK_MATTER_RATE_TERMS_HOURLY_TARIFF", "HOURLY_TARIFF IN ('None', 'Flat', 'Maximum')");
                table.ForeignKey(
                    name: "FK_MATTER_RATE_TERMS_RATE_TABLE_RATE_TABLE_ID",
                    column: x => x.RATE_TABLE_ID,
                    principalTable: "RATE_TABLE",
                    principalColumn: "ID",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "RATE_TABLE_VERSION",
            columns: table => new
            {
                ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                RATE_TABLE_ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                EFFECTIVE_FROM = table.Column<string>(type: "NVARCHAR2(10)", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_RATE_TABLE_VERSION", x => x.ID);
                table.ForeignKey(
                    name: "FK_RATE_TABLE_VERSION_RATE_TABLE_RATE_TABLE_ID",
                    column: x => x.RATE_TABLE_ID,
                    principalTable: "RATE_TABLE",
                    principalColumn: "ID",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "RATE_TABLE_RATE",
            columns: table => new
            {
                CATEGORY_ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                VERSION_ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                RATE = table.Column<decimal>(type: "DECIMAL(18,4)", precision: 18, scale: 4, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_RATE_TABLE_RATE", x => new { x.VERSION_ID, x.CATEGORY_ID });
                table.CheckConstraint("CK_RATE_TABLE_RATE_RATE", "RATE BETWEEN 0 AND 99999999999999");
                table.ForeignKey(
                    name: "FK_RATE_TABLE_RATE_RATE_TABLE_VERSION_VERSION_ID",
                    column: x => x.VERSION_ID,
                    principalTable: "RATE_TABLE_VERSION",
                    principalColumn: "ID",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_CLIENT_RATE_DEFAULT_RATE_TABLE_ID",
            table: "CLIENT_RATE_DEFAULT",
            column: "RATE_TABLE_ID");

        migrationBuilder.CreateIndex(
            name: "IX_MATTER_RATE_TERMS_LEGACY_SOURCE_LEGACY_ID",
            table: "MATTER_RATE_TERMS",
            columns: new[] { "LEGACY_SOURCE", "LEGACY_ID" },
            unique: true,
            filter: "\"LEGACY_SOURCE\" IS NOT NULL AND \"LEGACY_ID\" IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "IX_MATTER_RATE_TERMS_MATTER_ID_EFFECTIVE_FROM",
            table: "MATTER_RATE_TERMS",
            columns: new[] { "MATTER_ID", "EFFECTIVE_FROM" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_MATTER_RATE_TERMS_RATE_TABLE_ID",
            table: "MATTER_RATE_TERMS",
            column: "RATE_TABLE_ID");

        migrationBuilder.CreateIndex(
            name: "IX_RATE_CHANGE_SUBJECT_SUBJECT_ID_CHANGED_AT",
            table: "RATE_CHANGE",
            columns: new[] { "SUBJECT", "SUBJECT_ID", "CHANGED_AT" });

        migrationBuilder.CreateIndex(
            name: "IX_RATE_TABLE_CODE",
            table: "RATE_TABLE",
            column: "CODE",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_RATE_TABLE_LEGACY_SOURCE_LEGACY_ID",
            table: "RATE_TABLE",
            columns: new[] { "LEGACY_SOURCE", "LEGACY_ID" },
            unique: true,
            filter: "\"LEGACY_SOURCE\" IS NOT NULL AND \"LEGACY_ID\" IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "IX_RATE_TABLE_NAME_SEARCH",
            table: "RATE_TABLE",
            column: "NAME_SEARCH");

        migrationBuilder.CreateIndex(
            name: "IX_RATE_TABLE_RATE_CATEGORY_ID",
            table: "RATE_TABLE_RATE",
            column: "CATEGORY_ID");

        migrationBuilder.CreateIndex(
            name: "IX_RATE_TABLE_VERSION_RATE_TABLE_ID_EFFECTIVE_FROM",
            table: "RATE_TABLE_VERSION",
            columns: new[] { "RATE_TABLE_ID", "EFFECTIVE_FROM" },
            unique: true);
        migrationBuilder.Sql("CREATE UNIQUE INDEX UX_RATE_TABLE_CODE_UPPER ON RATE_TABLE (UPPER(CODE))"); // codes are unique ignoring case
        // Time & Expense's category and Legal's matter and client (ADR-0031): both modules are migrated before Billing.
        migrationBuilder.Sql("ALTER TABLE RATE_TABLE_RATE ADD CONSTRAINT FK_RATE_TABLE_RATE_CATEGORY FOREIGN KEY (CATEGORY_ID) REFERENCES CATEGORY (ID)");
        migrationBuilder.Sql("ALTER TABLE MATTER_RATE_TERMS ADD CONSTRAINT FK_MATTER_RATE_TERMS_MATTER FOREIGN KEY (MATTER_ID) REFERENCES MATTER (ID)");
        migrationBuilder.Sql("ALTER TABLE CLIENT_RATE_DEFAULT ADD CONSTRAINT FK_CLIENT_RATE_DEFAULT_CLIENT FOREIGN KEY (CLIENT_ID) REFERENCES CLIENT (ID)");

    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "CLIENT_RATE_DEFAULT");

        migrationBuilder.DropTable(
            name: "MATTER_RATE_TERMS");

        migrationBuilder.DropTable(
            name: "RATE_CHANGE");

        migrationBuilder.DropTable(
            name: "RATE_TABLE_RATE");

        migrationBuilder.DropTable(
            name: "RATE_TABLE_VERSION");

        migrationBuilder.DropTable(
            name: "RATE_TABLE");
    }
}
