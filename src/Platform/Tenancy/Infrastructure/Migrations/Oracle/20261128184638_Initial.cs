using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Platform.Tenancy.Infrastructure.Migrations.Oracle;

/// <inheritdoc />
public partial class Initial : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.EnsureSchema(
            name: "PLATFORM");

        migrationBuilder.CreateTable(
            name: "TENANT",
            schema: "PLATFORM",
            columns: table => new
            {
                ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                SLUG = table.Column<string>(type: "NVARCHAR2(41)", maxLength: 41, nullable: false),
                NAME = table.Column<string>(type: "NVARCHAR2(200)", maxLength: 200, nullable: false),
                SCHEMA_NAME = table.Column<string>(type: "NVARCHAR2(48)", maxLength: 48, nullable: false),
                CREATED_AT = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_TENANT", x => x.ID);
            });

        migrationBuilder.CreateIndex(
            name: "IX_TENANT_SCHEMA_NAME",
            schema: "PLATFORM",
            table: "TENANT",
            column: "SCHEMA_NAME",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_TENANT_SLUG",
            schema: "PLATFORM",
            table: "TENANT",
            column: "SLUG",
            unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "TENANT",
            schema: "PLATFORM");
    }
}
