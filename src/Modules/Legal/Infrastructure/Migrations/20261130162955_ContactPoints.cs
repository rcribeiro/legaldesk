using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.Legal.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class ContactPoints : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "archived_at",
                table: "person_address",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "label",
                table: "person_address",
                type: "character varying(60)",
                maxLength: 60,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "phone_digits",
                table: "person",
                type: "character varying(60)",
                maxLength: 60,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "person_email",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    address = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    label = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    main = table.Column<bool>(type: "boolean", nullable: false),
                    archived_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    legacy_id = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    person_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_person_email", x => x.id);
                    table.ForeignKey(
                        name: "fk_person_email_person_person_id",
                        column: x => x.person_id,
                        principalTable: "person",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "person_phone",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    phone_number = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    digits = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    whatsapp = table.Column<bool>(type: "boolean", nullable: false),
                    label = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    main = table.Column<bool>(type: "boolean", nullable: false),
                    archived_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    legacy_id = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    person_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_person_phone", x => x.id);
                    table.CheckConstraint("CK_PERSON_PHONE_KIND", "kind IN ('Mobile', 'Landline', 'Fax', 'Other')");
                    table.ForeignKey(
                        name: "fk_person_phone_person_person_id",
                        column: x => x.person_id,
                        principalTable: "person",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "person_social_profile",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    network = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    handle = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    handle_key = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    external_id = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    label = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    main = table.Column<bool>(type: "boolean", nullable: false),
                    archived_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    legacy_id = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    person_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_person_social_profile", x => x.id);
                    table.CheckConstraint("CK_PERSON_SOCIAL_PROFILE_NETWORK", "network IN ('LinkedIn', 'Instagram', 'Facebook', 'X', 'YouTube', 'TikTok', 'Website', 'Other')");
                    table.ForeignKey(
                        name: "fk_person_social_profile_person_person_id",
                        column: x => x.person_id,
                        principalTable: "person",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_person_phone_digits",
                table: "person",
                column: "phone_digits");

            migrationBuilder.CreateIndex(
                name: "ix_person_email_person_id_id",
                table: "person_email",
                columns: new[] { "person_id", "id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_person_phone_digits1",
                table: "person_phone",
                column: "digits");

            migrationBuilder.CreateIndex(
                name: "ix_person_phone_person_id_id",
                table: "person_phone",
                columns: new[] { "person_id", "id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_person_social_profile_person_id_id",
                table: "person_social_profile",
                columns: new[] { "person_id", "id" },
                unique: true);
    
        // The single e-mail and phone of every Person become its main e-mail and main phone (ADR-0035 §1). One of each per
        // Person, so the Person's id is also a unique id for the new row; person.email and person.phone stay as the main
        // values (and phone_digits as the main phone's digits) until a later slice drops them.
        migrationBuilder.Sql(
            "INSERT INTO person_email (id, person_id, address, main) SELECT id, id, email, TRUE FROM person WHERE email IS NOT NULL");
        migrationBuilder.Sql(
            "INSERT INTO person_phone (id, person_id, phone_number, digits, kind, whatsapp, main) " +
            "SELECT id, id, phone, NULLIF(regexp_replace(phone, '[^0-9]', '', 'g'), ''), 'Other', FALSE, TRUE FROM person WHERE phone IS NOT NULL");
        migrationBuilder.Sql("UPDATE person SET phone_digits = NULLIF(regexp_replace(phone, '[^0-9]', '', 'g'), '') WHERE phone IS NOT NULL");

        // At most one main entry per Person among those not archived (integrity, ADR-0003), checked at commit so a save
        // that moves "main" from one row to another passes. The application enforces it too (OneMainContactPoint).
        foreach (var table in new[] { "person_email", "person_phone", "person_social_profile" })
        {
            migrationBuilder.Sql(
                $"ALTER TABLE {table} ADD CONSTRAINT {table}_one_main EXCLUDE USING btree (person_id WITH =) " +
                "WHERE (main AND archived_at IS NULL) DEFERRABLE INITIALLY DEFERRED");
        }
    }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "person_email");

            migrationBuilder.DropTable(
                name: "person_phone");

            migrationBuilder.DropTable(
                name: "person_social_profile");

            migrationBuilder.DropIndex(
                name: "ix_person_phone_digits",
                table: "person");

            migrationBuilder.DropColumn(
                name: "archived_at",
                table: "person_address");

            migrationBuilder.DropColumn(
                name: "label",
                table: "person_address");

            migrationBuilder.DropColumn(
                name: "phone_digits",
                table: "person");
        }
    }
}
