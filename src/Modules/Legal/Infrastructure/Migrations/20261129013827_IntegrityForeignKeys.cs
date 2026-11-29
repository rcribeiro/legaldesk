using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.Legal.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class IntegrityForeignKeys : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {

            migrationBuilder.DropIndex(
                name: "ix_person_address_person_id",
                table: "person_address");

            migrationBuilder.CreateTable(
                name: "client_status_change",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    client_id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    reason = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    changed_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    changed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_client_status_change", x => x.id);
                    table.CheckConstraint("CK_CLIENT_STATUS_CHANGE_KIND", "kind IN ('Closed', 'Reopened', 'TimeEntriesBlocked', 'TimeEntriesUnblocked', 'ExpensesBlocked', 'ExpensesUnblocked', 'Deactivated', 'Reactivated')");
                    table.ForeignKey(
                        name: "fk_client_status_change_client_client_id",
                        column: x => x.client_id,
                        principalTable: "client",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "matter_status_change",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    matter_id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    reason = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    changed_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    changed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_matter_status_change", x => x.id);
                    table.CheckConstraint("CK_MATTER_STATUS_CHANGE_KIND", "kind IN ('Closed', 'Reopened', 'TimeEntriesBlocked', 'TimeEntriesUnblocked', 'ExpensesBlocked', 'ExpensesUnblocked', 'Deactivated', 'Reactivated')");
                    table.ForeignKey(
                        name: "fk_matter_status_change_matter_matter_id",
                        column: x => x.matter_id,
                        principalTable: "matter",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_person_address_person_id_id",
                table: "person_address",
                columns: new[] { "person_id", "id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_client_status_change_client_id_changed_at",
                table: "client_status_change",
                columns: new[] { "client_id", "changed_at" });

            migrationBuilder.CreateIndex(
                name: "ix_matter_status_change_matter_id_changed_at",
                table: "matter_status_change",
                columns: new[] { "matter_id", "changed_at" });

            // Keep the history: copy each record's status changes into its own table (ADR-0016: no polymorphic references).
            migrationBuilder.Sql("INSERT INTO client_status_change (id, client_id, kind, reason, changed_by, changed_at) SELECT id, entity_id, kind, reason, changed_by, changed_at FROM status_change WHERE entity_type = 'client'");
            migrationBuilder.Sql("INSERT INTO matter_status_change (id, matter_id, kind, reason, changed_by, changed_at) SELECT id, entity_id, kind, reason, changed_by, changed_at FROM status_change WHERE entity_type = 'matter'");
            migrationBuilder.DropTable(name: "status_change");

            // A Payor's address must be one of that Payor's addresses (EF can't model a key on an owned type, so it is written
            // here); deferred to commit, so a Pre-load that replaces addresses and Payors in one save never trips it.
            migrationBuilder.Sql("ALTER TABLE matter_payor ADD CONSTRAINT fk_matter_payor_person_address FOREIGN KEY (person_id, address_id) REFERENCES person_address (person_id, id) DEFERRABLE INITIALLY DEFERRED");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("ALTER TABLE matter_payor DROP CONSTRAINT fk_matter_payor_person_address");

            migrationBuilder.DropIndex(
                name: "ix_person_address_person_id_id",
                table: "person_address");

            migrationBuilder.CreateTable(
                name: "status_change",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    changed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    changed_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    entity_id = table.Column<Guid>(type: "uuid", nullable: false),
                    entity_type = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    kind = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    reason = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_status_change", x => x.id);
                    table.CheckConstraint("CK_STATUS_CHANGE_KIND", "kind IN ('Closed', 'Reopened', 'TimeEntriesBlocked', 'TimeEntriesUnblocked', 'ExpensesBlocked', 'ExpensesUnblocked', 'Deactivated', 'Reactivated')");
                });

            migrationBuilder.CreateIndex(
                name: "ix_person_address_person_id",
                table: "person_address",
                column: "person_id");

            migrationBuilder.CreateIndex(
                name: "ix_status_change_entity_type_entity_id_changed_at",
                table: "status_change",
                columns: new[] { "entity_type", "entity_id", "changed_at" });

            migrationBuilder.Sql("INSERT INTO status_change (id, entity_type, entity_id, kind, reason, changed_by, changed_at) SELECT id, 'client', client_id, kind, reason, changed_by, changed_at FROM client_status_change");
            migrationBuilder.Sql("INSERT INTO status_change (id, entity_type, entity_id, kind, reason, changed_by, changed_at) SELECT id, 'matter', matter_id, kind, reason, changed_by, changed_at FROM matter_status_change");
            migrationBuilder.DropTable(
                name: "client_status_change");

            migrationBuilder.DropTable(
                name: "matter_status_change");
        }
    }
}
