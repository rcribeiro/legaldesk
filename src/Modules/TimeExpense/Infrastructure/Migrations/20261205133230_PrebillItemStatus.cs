using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.TimeExpense.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class PrebillItemStatus : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<string>(
                name: "action",
                table: "time_entry_approval_history",
                type: "character varying(32)",
                maxLength: 32,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(20)",
                oldMaxLength: 20);

            migrationBuilder.AddColumn<Guid>(
                name: "invoice_ref",
                table: "time_entry",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "prebill_item_sync",
                columns: table => new
                {
                    prebill_id = table.Column<Guid>(type: "uuid", nullable: false),
                    generation = table.Column<int>(type: "integer", nullable: false),
                    target = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    invoice_ref = table.Column<Guid>(type: "uuid", nullable: true),
                    after_entry_id = table.Column<Guid>(type: "uuid", nullable: true),
                    applied = table.Column<int>(type: "integer", nullable: false),
                    total = table.Column<int>(type: "integer", nullable: false),
                    finished = table.Column<bool>(type: "boolean", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_prebill_item_sync", x => x.prebill_id);
                    table.CheckConstraint("CK_PREBILL_ITEM_SYNC_TARGET", "target IN ('billed', 'on-prebill', 'released')");
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "prebill_item_sync");

            migrationBuilder.DropColumn(
                name: "invoice_ref",
                table: "time_entry");

            migrationBuilder.AlterColumn<string>(
                name: "action",
                table: "time_entry_approval_history",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(32)",
                oldMaxLength: 32);
        }
    }
}
