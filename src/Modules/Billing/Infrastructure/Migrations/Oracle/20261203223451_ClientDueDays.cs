using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.Billing.Infrastructure.Migrations.Oracle
{
    /// <inheritdoc />
    public partial class ClientDueDays : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<string>(
                name: "TERMS",
                table: "CLIENT_PAYMENT_TERMS",
                type: "CLOB",
                nullable: true,
                oldClrType: typeof(string),
                oldType: "CLOB");

            migrationBuilder.AddColumn<int>(
                name: "DAYS_FOREIGN",
                table: "CLIENT_PAYMENT_TERMS",
                type: "NUMBER(10)",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "DAYS_NATIONAL",
                table: "CLIENT_PAYMENT_TERMS",
                type: "NUMBER(10)",
                nullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "CK_CLIENT_PAYMENT_TERMS_DAYS_FOREIGN",
                table: "CLIENT_PAYMENT_TERMS",
                sql: "DAYS_FOREIGN BETWEEN 0 AND 365");

            migrationBuilder.AddCheckConstraint(
                name: "CK_CLIENT_PAYMENT_TERMS_DAYS_NATIONAL",
                table: "CLIENT_PAYMENT_TERMS",
                sql: "DAYS_NATIONAL BETWEEN 0 AND 365");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_CLIENT_PAYMENT_TERMS_DAYS_FOREIGN",
                table: "CLIENT_PAYMENT_TERMS");

            migrationBuilder.DropCheckConstraint(
                name: "CK_CLIENT_PAYMENT_TERMS_DAYS_NATIONAL",
                table: "CLIENT_PAYMENT_TERMS");

            migrationBuilder.DropColumn(
                name: "DAYS_FOREIGN",
                table: "CLIENT_PAYMENT_TERMS");

            migrationBuilder.DropColumn(
                name: "DAYS_NATIONAL",
                table: "CLIENT_PAYMENT_TERMS");

            migrationBuilder.AlterColumn<string>(
                name: "TERMS",
                table: "CLIENT_PAYMENT_TERMS",
                type: "CLOB",
                nullable: false,
                defaultValue: "",
                oldClrType: typeof(string),
                oldType: "CLOB",
                oldNullable: true);
        }
    }
}
