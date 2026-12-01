using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.Billing.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class RateTables : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "rate_change",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    subject = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    subject_id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    change_month = table.Column<DateOnly>(type: "date", nullable: true),
                    detail = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    changed_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    changed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_rate_change", x => x.id);
                    table.CheckConstraint("CK_RATE_CHANGE_KIND", "kind IN ('Created', 'Updated', 'VersionSaved', 'VersionRemoved', 'Removed')");
                    table.CheckConstraint("CK_RATE_CHANGE_SUBJECT", "subject IN ('RateTable', 'MatterRateTerms', 'ClientRateDefault')");
                });

            migrationBuilder.CreateTable(
                name: "rate_table",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    code = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    name_search = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    active = table.Column<bool>(type: "boolean", nullable: false),
                    latest_version_from = table.Column<DateOnly>(type: "date", nullable: false),
                    legacy_source = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    legacy_id = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    created_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_rate_table", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "client_rate_default",
                columns: table => new
                {
                    client_id = table.Column<Guid>(type: "uuid", nullable: false),
                    rate_table_id = table.Column<Guid>(type: "uuid", nullable: false),
                    updated_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_client_rate_default", x => x.client_id);
                    table.ForeignKey(
                        name: "fk_client_rate_default_rate_table_rate_table_id",
                        column: x => x.rate_table_id,
                        principalTable: "rate_table",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "matter_rate_terms",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    matter_id = table.Column<Guid>(type: "uuid", nullable: false),
                    effective_from = table.Column<DateOnly>(type: "date", nullable: false),
                    rate_table_id = table.Column<Guid>(type: "uuid", nullable: false),
                    hourly_tariff = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    tariff_amount = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: true),
                    inherit_parent_rules = table.Column<bool>(type: "boolean", nullable: false),
                    legacy_source = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    legacy_id = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    created_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_matter_rate_terms", x => x.id);
                    table.CheckConstraint("CK_MATTER_RATE_TERMS_HOURLY_TARIFF", "hourly_tariff IN ('None', 'Flat', 'Maximum')");
                    table.ForeignKey(
                        name: "fk_matter_rate_terms_rate_table_rate_table_id",
                        column: x => x.rate_table_id,
                        principalTable: "rate_table",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "rate_table_version",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    rate_table_id = table.Column<Guid>(type: "uuid", nullable: false),
                    effective_from = table.Column<DateOnly>(type: "date", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_rate_table_version", x => x.id);
                    table.ForeignKey(
                        name: "fk_rate_table_version_rate_table_rate_table_id",
                        column: x => x.rate_table_id,
                        principalTable: "rate_table",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "rate_table_rate",
                columns: table => new
                {
                    category_id = table.Column<Guid>(type: "uuid", nullable: false),
                    version_id = table.Column<Guid>(type: "uuid", nullable: false),
                    rate = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_rate_table_rate", x => new { x.version_id, x.category_id });
                    table.CheckConstraint("CK_RATE_TABLE_RATE_RATE", "rate BETWEEN 0 AND 99999999999999");
                    table.ForeignKey(
                        name: "fk_rate_table_rate_rate_table_version_version_id",
                        column: x => x.version_id,
                        principalTable: "rate_table_version",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_client_rate_default_rate_table_id",
                table: "client_rate_default",
                column: "rate_table_id");

            migrationBuilder.CreateIndex(
                name: "ix_matter_rate_terms_legacy_source_legacy_id",
                table: "matter_rate_terms",
                columns: new[] { "legacy_source", "legacy_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_matter_rate_terms_matter_id_effective_from",
                table: "matter_rate_terms",
                columns: new[] { "matter_id", "effective_from" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_matter_rate_terms_rate_table_id",
                table: "matter_rate_terms",
                column: "rate_table_id");

            migrationBuilder.CreateIndex(
                name: "ix_rate_change_subject_subject_id_changed_at",
                table: "rate_change",
                columns: new[] { "subject", "subject_id", "changed_at" });

            migrationBuilder.CreateIndex(
                name: "ix_rate_table_code",
                table: "rate_table",
                column: "code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_rate_table_legacy_source_legacy_id",
                table: "rate_table",
                columns: new[] { "legacy_source", "legacy_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_rate_table_name_search",
                table: "rate_table",
                column: "name_search");

            migrationBuilder.CreateIndex(
                name: "ix_rate_table_rate_category_id",
                table: "rate_table_rate",
                column: "category_id");

            migrationBuilder.CreateIndex(
                name: "ix_rate_table_version_rate_table_id_effective_from",
                table: "rate_table_version",
                columns: new[] { "rate_table_id", "effective_from" },
                unique: true);

            migrationBuilder.Sql("CREATE UNIQUE INDEX ux_rate_table_code_upper ON rate_table (UPPER(code))"); // codes are unique ignoring case
            // Time & Expense's category and Legal's matter and client (ADR-0031): both modules are migrated before Billing.
            migrationBuilder.Sql("ALTER TABLE rate_table_rate ADD CONSTRAINT fk_rate_table_rate_category FOREIGN KEY (category_id) REFERENCES category (id) ON DELETE RESTRICT");
            migrationBuilder.Sql("ALTER TABLE matter_rate_terms ADD CONSTRAINT fk_matter_rate_terms_matter FOREIGN KEY (matter_id) REFERENCES matter (id) ON DELETE RESTRICT");
            migrationBuilder.Sql("ALTER TABLE client_rate_default ADD CONSTRAINT fk_client_rate_default_client FOREIGN KEY (client_id) REFERENCES client (id) ON DELETE RESTRICT");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "client_rate_default");

            migrationBuilder.DropTable(
                name: "matter_rate_terms");

            migrationBuilder.DropTable(
                name: "rate_change");

            migrationBuilder.DropTable(
                name: "rate_table_rate");

            migrationBuilder.DropTable(
                name: "rate_table_version");

            migrationBuilder.DropTable(
                name: "rate_table");
        }
    }
}
