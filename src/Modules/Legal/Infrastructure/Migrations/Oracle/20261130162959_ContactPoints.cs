using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.Legal.Infrastructure.Migrations.Oracle;

/// <inheritdoc />
public partial class ContactPoints : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "ARCHIVED_AT",
            table: "PERSON_ADDRESS",
            type: "TIMESTAMP(7) WITH TIME ZONE",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "LABEL",
            table: "PERSON_ADDRESS",
            type: "NVARCHAR2(60)",
            maxLength: 60,
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "PHONE_DIGITS",
            table: "PERSON",
            type: "NVARCHAR2(60)",
            maxLength: 60,
            nullable: true);

        migrationBuilder.CreateTable(
            name: "PERSON_EMAIL",
            columns: table => new
            {
                ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                ADDRESS = table.Column<string>(type: "NVARCHAR2(200)", maxLength: 200, nullable: false),
                LABEL = table.Column<string>(type: "NVARCHAR2(60)", maxLength: 60, nullable: true),
                MAIN = table.Column<bool>(type: "NUMBER(1)", nullable: false),
                ARCHIVED_AT = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: true),
                LEGACY_ID = table.Column<string>(type: "NVARCHAR2(100)", maxLength: 100, nullable: true),
                PERSON_ID = table.Column<Guid>(type: "RAW(16)", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_PERSON_EMAIL", x => x.ID);
                table.ForeignKey(
                    name: "FK_PERSON_EMAIL_PERSON_PERSON_ID",
                    column: x => x.PERSON_ID,
                    principalTable: "PERSON",
                    principalColumn: "ID",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "PERSON_PHONE",
            columns: table => new
            {
                ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                PHONE_NUMBER = table.Column<string>(type: "NVARCHAR2(60)", maxLength: 60, nullable: false),
                DIGITS = table.Column<string>(type: "NVARCHAR2(60)", maxLength: 60, nullable: true),
                KIND = table.Column<string>(type: "NVARCHAR2(20)", maxLength: 20, nullable: false),
                WHATSAPP = table.Column<bool>(type: "NUMBER(1)", nullable: false),
                LABEL = table.Column<string>(type: "NVARCHAR2(60)", maxLength: 60, nullable: true),
                MAIN = table.Column<bool>(type: "NUMBER(1)", nullable: false),
                ARCHIVED_AT = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: true),
                LEGACY_ID = table.Column<string>(type: "NVARCHAR2(100)", maxLength: 100, nullable: true),
                PERSON_ID = table.Column<Guid>(type: "RAW(16)", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_PERSON_PHONE", x => x.ID);
                table.CheckConstraint("CK_PERSON_PHONE_KIND", "KIND IN ('Mobile', 'Landline', 'Fax', 'Other')");
                table.ForeignKey(
                    name: "FK_PERSON_PHONE_PERSON_PERSON_ID",
                    column: x => x.PERSON_ID,
                    principalTable: "PERSON",
                    principalColumn: "ID",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "PERSON_SOCIAL_PROFILE",
            columns: table => new
            {
                ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                NETWORK = table.Column<string>(type: "NVARCHAR2(20)", maxLength: 20, nullable: false),
                HANDLE = table.Column<string>(type: "NVARCHAR2(300)", maxLength: 300, nullable: false),
                HANDLE_KEY = table.Column<string>(type: "NVARCHAR2(300)", maxLength: 300, nullable: true),
                EXTERNAL_ID = table.Column<string>(type: "NVARCHAR2(200)", maxLength: 200, nullable: true),
                LABEL = table.Column<string>(type: "NVARCHAR2(60)", maxLength: 60, nullable: true),
                MAIN = table.Column<bool>(type: "NUMBER(1)", nullable: false),
                ARCHIVED_AT = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: true),
                LEGACY_ID = table.Column<string>(type: "NVARCHAR2(100)", maxLength: 100, nullable: true),
                PERSON_ID = table.Column<Guid>(type: "RAW(16)", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_PERSON_SOCIAL_PROFILE", x => x.ID);
                table.CheckConstraint("CK_PERSON_SOCIAL_PROFILE_NETWORK", "NETWORK IN ('LinkedIn', 'Instagram', 'Facebook', 'X', 'YouTube', 'TikTok', 'Website', 'Other')");
                table.ForeignKey(
                    name: "FK_PERSON_SOCIAL_PROFILE_PERSON_PERSON_ID",
                    column: x => x.PERSON_ID,
                    principalTable: "PERSON",
                    principalColumn: "ID",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_PERSON_PHONE_DIGITS",
            table: "PERSON",
            column: "PHONE_DIGITS");

        migrationBuilder.CreateIndex(
            name: "IX_PERSON_EMAIL_PERSON_ID_ID",
            table: "PERSON_EMAIL",
            columns: new[] { "PERSON_ID", "ID" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_PERSON_PHONE_DIGITS1",
            table: "PERSON_PHONE",
            column: "DIGITS");

        migrationBuilder.CreateIndex(
            name: "IX_PERSON_PHONE_PERSON_ID_ID",
            table: "PERSON_PHONE",
            columns: new[] { "PERSON_ID", "ID" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_PERSON_SOCIAL_PROFILE_PERSON_ID_ID",
            table: "PERSON_SOCIAL_PROFILE",
            columns: new[] { "PERSON_ID", "ID" },
            unique: true);

        // The single e-mail and phone of every Person become its main e-mail and main phone (ADR-0035 §1); see the PostgreSQL migration.
        migrationBuilder.Sql(
            "INSERT INTO PERSON_EMAIL (ID, PERSON_ID, ADDRESS, MAIN) SELECT ID, ID, EMAIL, 1 FROM PERSON WHERE EMAIL IS NOT NULL");
        migrationBuilder.Sql(
            "INSERT INTO PERSON_PHONE (ID, PERSON_ID, PHONE_NUMBER, DIGITS, KIND, WHATSAPP, MAIN) " +
            "SELECT ID, ID, PHONE, REGEXP_REPLACE(PHONE, '[^0-9]', ''), 'Other', 0, 1 FROM PERSON WHERE PHONE IS NOT NULL");
        migrationBuilder.Sql("UPDATE PERSON SET PHONE_DIGITS = REGEXP_REPLACE(PHONE, '[^0-9]', '') WHERE PHONE IS NOT NULL");

        // At most one main entry per Person among those not archived (integrity, ADR-0003): a unique, deferred constraint on a
        // virtual column that holds the Person only for the main, active row (NULLs are not compared).
        foreach (var table in new[] { "PERSON_EMAIL", "PERSON_PHONE", "PERSON_SOCIAL_PROFILE" })
        {
            migrationBuilder.Sql(
                $"ALTER TABLE {table} ADD (MAIN_PERSON_ID RAW(16) GENERATED ALWAYS AS " +
                "(CASE WHEN MAIN = 1 AND ARCHIVED_AT IS NULL THEN PERSON_ID END) VIRTUAL)");
            migrationBuilder.Sql($"ALTER TABLE {table} ADD CONSTRAINT {table}_ONE_MAIN UNIQUE (MAIN_PERSON_ID) DEFERRABLE INITIALLY DEFERRED");
        }
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "PERSON_EMAIL");

        migrationBuilder.DropTable(
            name: "PERSON_PHONE");

        migrationBuilder.DropTable(
            name: "PERSON_SOCIAL_PROFILE");

        migrationBuilder.DropIndex(
            name: "IX_PERSON_PHONE_DIGITS",
            table: "PERSON");

        migrationBuilder.DropColumn(
            name: "ARCHIVED_AT",
            table: "PERSON_ADDRESS");

        migrationBuilder.DropColumn(
            name: "LABEL",
            table: "PERSON_ADDRESS");

        migrationBuilder.DropColumn(
            name: "PHONE_DIGITS",
            table: "PERSON");
    }
}
