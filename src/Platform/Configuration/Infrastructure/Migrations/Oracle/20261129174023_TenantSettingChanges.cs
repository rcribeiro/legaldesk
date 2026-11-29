using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Platform.Configuration.Infrastructure.Migrations.Oracle;

/// <inheritdoc />
public partial class TenantSettingChanges : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "TENANT_SETTING_CHANGE",
            columns: table => new
            {
                ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                VERSION_NUMBER = table.Column<int>(type: "NUMBER(10)", nullable: false),
                SETTING_KEY = table.Column<string>(type: "NVARCHAR2(100)", maxLength: 100, nullable: false),
                OLD_VALUE = table.Column<string>(type: "NVARCHAR2(2000)", maxLength: 2000, nullable: true),
                NEW_VALUE = table.Column<string>(type: "NVARCHAR2(2000)", maxLength: 2000, nullable: true),
                CHANGED_BY = table.Column<string>(type: "NVARCHAR2(200)", maxLength: 200, nullable: false),
                CHANGED_AT = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_TENANT_SETTING_CHANGE", x => x.ID);
            });

        migrationBuilder.CreateIndex(
            name: "IX_TENANT_SETTING_CHANGE_VERSION_NUMBER",
            table: "TENANT_SETTING_CHANGE",
            column: "VERSION_NUMBER");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "TENANT_SETTING_CHANGE");
    }
}
