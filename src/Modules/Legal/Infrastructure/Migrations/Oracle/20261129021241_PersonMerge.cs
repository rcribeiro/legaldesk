using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.Legal.Infrastructure.Migrations.Oracle;

/// <inheritdoc />
public partial class PersonMerge : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "MERGED_AT",
            table: "PERSON",
            type: "TIMESTAMP(7) WITH TIME ZONE",
            nullable: true);

        migrationBuilder.AddColumn<Guid>(
            name: "MERGED_INTO_ID",
            table: "PERSON",
            type: "RAW(16)",
            nullable: true);

        migrationBuilder.CreateTable(
            name: "PERSON_MERGE",
            columns: table => new
            {
                ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                KEPT_PERSON_ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                MERGED_PERSON_ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                MERGED_BY = table.Column<string>(type: "NVARCHAR2(200)", maxLength: 200, nullable: false),
                MERGED_AT = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: false),
                MERGED_IDENTITY = table.Column<string>(type: "CLOB", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_PERSON_MERGE", x => x.ID);
                table.CheckConstraint("CK_PERSON_MERGE_MERGED_IDENTITY", "MERGED_IDENTITY IS JSON");
                table.ForeignKey(
                    name: "FK_PERSON_MERGE_PERSON_KEPT_PERSON_ID",
                    column: x => x.KEPT_PERSON_ID,
                    principalTable: "PERSON",
                    principalColumn: "ID",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_PERSON_MERGE_PERSON_MERGED_PERSON_ID",
                    column: x => x.MERGED_PERSON_ID,
                    principalTable: "PERSON",
                    principalColumn: "ID",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "IX_PERSON_MERGED_INTO_ID",
            table: "PERSON",
            column: "MERGED_INTO_ID");

        migrationBuilder.CreateIndex(
            name: "IX_PERSON_MERGE_KEPT_PERSON_ID",
            table: "PERSON_MERGE",
            column: "KEPT_PERSON_ID");

        migrationBuilder.CreateIndex(
            name: "IX_PERSON_MERGE_MERGED_PERSON_ID",
            table: "PERSON_MERGE",
            column: "MERGED_PERSON_ID",
            unique: true);

        migrationBuilder.AddForeignKey(
            name: "FK_PERSON_PERSON_MERGED_INTO_ID",
            table: "PERSON",
            column: "MERGED_INTO_ID",
            principalTable: "PERSON",
            principalColumn: "ID",
            onDelete: ReferentialAction.Restrict);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "FK_PERSON_PERSON_MERGED_INTO_ID",
            table: "PERSON");

        migrationBuilder.DropTable(
            name: "PERSON_MERGE");

        migrationBuilder.DropIndex(
            name: "IX_PERSON_MERGED_INTO_ID",
            table: "PERSON");

        migrationBuilder.DropColumn(
            name: "MERGED_AT",
            table: "PERSON");

        migrationBuilder.DropColumn(
            name: "MERGED_INTO_ID",
            table: "PERSON");
    }
}
