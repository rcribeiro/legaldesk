using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.Legal.Infrastructure.Migrations.Oracle
{
    /// <inheritdoc />
    public partial class MatterCodes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "CODE",
                table: "MATTER",
                type: "NVARCHAR2(120)",
                maxLength: 120,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CODE_FORMAT",
                table: "MATTER",
                type: "NVARCHAR2(40)",
                maxLength: 40,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CODE_KEY",
                table: "MATTER",
                type: "NVARCHAR2(120)",
                maxLength: 120,
                nullable: true);

            // The codes of the Matters already here, in the default format (set-based); keys two Matters share are set apart
            // for the background rewrite, so the unique index never stops the migration (ADR-0052).
            foreach (var sql in LegalDesk.Modules.Legal.Infrastructure.MatterCodesBackfill.Sql(oracle: true))
            {
                migrationBuilder.Sql(sql);
            }

            // Plain DDL: the provider's AlterColumn looks the column up in USER_TAB_COLUMNS, which misses a Tenant schema reached
            // through CURRENT_SCHEMA (ORA-01403).
            migrationBuilder.Sql("ALTER TABLE MATTER MODIFY (CODE NOT NULL, CODE_FORMAT NOT NULL, CODE_KEY NOT NULL)");

            migrationBuilder.CreateIndex(
                name: "IX_MATTER_CODE_FORMAT",
                table: "MATTER",
                column: "CODE_FORMAT");

            migrationBuilder.CreateIndex(
                name: "IX_MATTER_CODE_KEY",
                table: "MATTER",
                column: "CODE_KEY",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_MATTER_MATTER_NUMBER",
                table: "MATTER",
                column: "MATTER_NUMBER");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_MATTER_CODE_FORMAT",
                table: "MATTER");

            migrationBuilder.DropIndex(
                name: "IX_MATTER_CODE_KEY",
                table: "MATTER");

            migrationBuilder.DropIndex(
                name: "IX_MATTER_MATTER_NUMBER",
                table: "MATTER");

            migrationBuilder.DropColumn(
                name: "CODE",
                table: "MATTER");

            migrationBuilder.DropColumn(
                name: "CODE_FORMAT",
                table: "MATTER");

            migrationBuilder.DropColumn(
                name: "CODE_KEY",
                table: "MATTER");
        }
    }
}
