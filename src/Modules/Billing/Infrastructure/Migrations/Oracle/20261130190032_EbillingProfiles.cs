using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.Billing.Infrastructure.Migrations.Oracle;

/// <inheritdoc />
public partial class EbillingProfiles : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "EBILLING_PROFILE",
            columns: table => new
            {
                CLIENT_ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                ENABLED = table.Column<bool>(type: "NUMBER(1)", nullable: false),
                CODE_SET_ID = table.Column<Guid>(type: "RAW(16)", nullable: true),
                REQUIRES_TASK = table.Column<bool>(type: "NUMBER(1)", nullable: false),
                REQUIRES_ACTIVITY = table.Column<bool>(type: "NUMBER(1)", nullable: false),
                REQUIRES_EXPENSE = table.Column<bool>(type: "NUMBER(1)", nullable: false),
                LEDES_FORMAT = table.Column<string>(type: "NVARCHAR2(20)", maxLength: 20, nullable: true),
                CREATED_BY = table.Column<string>(type: "NVARCHAR2(200)", maxLength: 200, nullable: false),
                CREATED_AT = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: false),
                UPDATED_BY = table.Column<string>(type: "NVARCHAR2(200)", maxLength: 200, nullable: false),
                UPDATED_AT = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: false),
                VERSION = table.Column<int>(type: "NUMBER(10)", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_EBILLING_PROFILE", x => x.CLIENT_ID);
                table.CheckConstraint("CK_EBILLING_PROFILE_LEDES_FORMAT", "LEDES_FORMAT IN ('Ledes1998B', 'Ledes1998BIV2', 'Ledes1998BIV5', 'LedesXml20', 'LedesXml21', 'LedesXml22')");
            });

        migrationBuilder.CreateIndex(
            name: "IX_EBILLING_PROFILE_CODE_SET_ID",
            table: "EBILLING_PROFILE",
            column: "CODE_SET_ID");

        // Legal's client and Time & Expense's ebilling_code_set (ADR-0031): both modules are migrated before Billing.
        migrationBuilder.Sql("ALTER TABLE EBILLING_PROFILE ADD CONSTRAINT FK_EBILLING_PROFILE_CLIENT FOREIGN KEY (CLIENT_ID) REFERENCES CLIENT (ID)");
        migrationBuilder.Sql("ALTER TABLE EBILLING_PROFILE ADD CONSTRAINT FK_EBILLING_PROFILE_CODE_SET FOREIGN KEY (CODE_SET_ID) REFERENCES EBILLING_CODE_SET (ID)");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "EBILLING_PROFILE");
    }
}
