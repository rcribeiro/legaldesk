using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.Legal.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class PortableSchema : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_person_tax_id",
                table: "person");

            migrationBuilder.RenameColumn(
                name: "number",
                table: "person_address",
                newName: "street_number");


            migrationBuilder.RenameColumn(
                name: "share",
                table: "matter_payor",
                newName: "share_percent");


            migrationBuilder.RenameColumn(
                name: "number",
                table: "matter",
                newName: "matter_number");

            migrationBuilder.RenameIndex(
                name: "ix_matter_client_id_number",
                table: "matter",
                newName: "ix_matter_client_id_matter_number");

            migrationBuilder.RenameColumn(
                name: "value",
                table: "counter",
                newName: "counter_value");

            migrationBuilder.RenameColumn(
                name: "key",
                table: "counter",
                newName: "counter_key");


            // xmin was PostgreSQL's system column; the portable version is a real column (ADR-0026).
            migrationBuilder.AddColumn<int>(
                name: "version",
                table: "person",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            // xmin was PostgreSQL's system column; the portable version is a real column (ADR-0026).
            migrationBuilder.AddColumn<int>(
                name: "version",
                table: "matter",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            // xmin was PostgreSQL's system column; the portable version is a real column (ADR-0026).
            migrationBuilder.AddColumn<int>(
                name: "version",
                table: "client",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.CreateIndex(
                name: "ix_person_tax_id",
                table: "person",
                column: "tax_id",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_person_tax_id",
                table: "person");

            migrationBuilder.RenameColumn(
                name: "street_number",
                table: "person_address",
                newName: "number");


            migrationBuilder.RenameColumn(
                name: "share_percent",
                table: "matter_payor",
                newName: "share");


            migrationBuilder.RenameColumn(
                name: "matter_number",
                table: "matter",
                newName: "number");

            migrationBuilder.RenameIndex(
                name: "ix_matter_client_id_matter_number",
                table: "matter",
                newName: "ix_matter_client_id_number");

            migrationBuilder.RenameColumn(
                name: "counter_value",
                table: "counter",
                newName: "value");

            migrationBuilder.RenameColumn(
                name: "counter_key",
                table: "counter",
                newName: "key");


            migrationBuilder.DropColumn(
                name: "version",
                table: "person");

            migrationBuilder.DropColumn(
                name: "version",
                table: "matter");

            migrationBuilder.DropColumn(
                name: "version",
                table: "client");

            migrationBuilder.CreateIndex(
                name: "ix_person_tax_id",
                table: "person",
                column: "tax_id",
                unique: true,
                filter: "tax_id IS NOT NULL");
        }
    }
}
