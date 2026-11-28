using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Platform.Configuration.Infrastructure.Migrations.Oracle;

/// <inheritdoc />
public partial class Initial : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "CONFIGURATION_VERSION",
            columns: table => new
            {
                ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                VERSION_NUMBER = table.Column<int>(type: "NUMBER(10)", nullable: true),
                STATUS = table.Column<string>(type: "NVARCHAR2(20)", maxLength: 20, nullable: false),
                CURRENT_SLOT = table.Column<string>(type: "NVARCHAR2(20)", maxLength: 20, nullable: true),
                DOCUMENT = table.Column<string>(type: "CLOB", nullable: false),
                BASED_ON = table.Column<int>(type: "NUMBER(10)", nullable: false),
                REVISION = table.Column<int>(type: "NUMBER(10)", nullable: false),
                CREATED_BY = table.Column<string>(type: "NVARCHAR2(200)", maxLength: 200, nullable: false),
                CREATED_AT = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: false),
                UPDATED_BY = table.Column<string>(type: "NVARCHAR2(200)", maxLength: 200, nullable: false),
                UPDATED_AT = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: false),
                PUBLISHED_BY = table.Column<string>(type: "NVARCHAR2(200)", maxLength: 200, nullable: true),
                PUBLISHED_AT = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: true),
                PUBLISH_COMMENT = table.Column<string>(type: "NVARCHAR2(500)", maxLength: 500, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_CONFIGURATION_VERSION", x => x.ID);
                table.CheckConstraint("CK_CONFIGURATION_VERSION_DOCUMENT", "DOCUMENT IS JSON");
            });

        migrationBuilder.CreateIndex(
            name: "IX_CONFIGURATION_VERSION_CURRENT_SLOT",
            table: "CONFIGURATION_VERSION",
            column: "CURRENT_SLOT",
            unique: true,
            filter: "\"CURRENT_SLOT\" IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "IX_CONFIGURATION_VERSION_VERSION_NUMBER",
            table: "CONFIGURATION_VERSION",
            column: "VERSION_NUMBER",
            unique: true,
            filter: "\"VERSION_NUMBER\" IS NOT NULL");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "CONFIGURATION_VERSION");
    }
}
