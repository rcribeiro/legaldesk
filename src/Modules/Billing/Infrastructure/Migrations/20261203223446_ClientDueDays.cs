using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.Billing.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class ClientDueDays : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<string>(
                name: "terms",
                table: "client_payment_terms",
                type: "jsonb",
                nullable: true,
                oldClrType: typeof(string),
                oldType: "jsonb");

            migrationBuilder.AddColumn<int>(
                name: "days_foreign",
                table: "client_payment_terms",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "days_national",
                table: "client_payment_terms",
                type: "integer",
                nullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "CK_CLIENT_PAYMENT_TERMS_DAYS_FOREIGN",
                table: "client_payment_terms",
                sql: "days_foreign BETWEEN 0 AND 365");

            migrationBuilder.AddCheckConstraint(
                name: "CK_CLIENT_PAYMENT_TERMS_DAYS_NATIONAL",
                table: "client_payment_terms",
                sql: "days_national BETWEEN 0 AND 365");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_CLIENT_PAYMENT_TERMS_DAYS_FOREIGN",
                table: "client_payment_terms");

            migrationBuilder.DropCheckConstraint(
                name: "CK_CLIENT_PAYMENT_TERMS_DAYS_NATIONAL",
                table: "client_payment_terms");

            migrationBuilder.DropColumn(
                name: "days_foreign",
                table: "client_payment_terms");

            migrationBuilder.DropColumn(
                name: "days_national",
                table: "client_payment_terms");

            // Rows with only days have no terms to keep: the earlier schema had no place for them.
            migrationBuilder.Sql("DELETE FROM client_payment_terms WHERE terms IS NULL");

            migrationBuilder.AlterColumn<string>(
                name: "terms",
                table: "client_payment_terms",
                type: "jsonb",
                nullable: false,
                oldClrType: typeof(string),
                oldType: "jsonb",
                oldNullable: true);
        }
    }
}
