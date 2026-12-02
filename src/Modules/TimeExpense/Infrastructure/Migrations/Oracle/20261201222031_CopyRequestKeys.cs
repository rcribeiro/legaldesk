using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.TimeExpense.Infrastructure.Migrations.Oracle;

/// <inheritdoc />
public partial class CopyRequestKeys : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "COPY_REQUEST_KEY",
            columns: table => new
            {
                KEY = table.Column<string>(type: "NVARCHAR2(64)", maxLength: 64, nullable: false),
                ENTRY_ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                CREATED_AT = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_COPY_REQUEST_KEY", x => x.KEY);
            });

        migrationBuilder.CreateIndex(
            name: "IX_COPY_REQUEST_KEY_CREATED_AT",
            table: "COPY_REQUEST_KEY",
            column: "CREATED_AT");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "COPY_REQUEST_KEY");
    }
}
