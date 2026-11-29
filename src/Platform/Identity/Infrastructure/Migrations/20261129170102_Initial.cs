using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Platform.Identity.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class Initial : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "access_change",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    occurred_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    changed_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    kind = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    profile_id = table.Column<Guid>(type: "uuid", nullable: true),
                    profile_name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    login = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    detail = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_access_change", x => x.id);
                    table.CheckConstraint("CK_ACCESS_CHANGE_KIND", "kind IN ('ProfileCreated', 'ProfileChanged', 'ProfileDeleted', 'UserProfilesChanged', 'ActiveProfileSwitched')");
                });

            migrationBuilder.CreateTable(
                name: "profile",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    built_in_key = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    name_key = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    description = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    default_slot = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: true),
                    all_permissions = table.Column<bool>(type: "boolean", nullable: false),
                    created_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_profile", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "profile_permission",
                columns: table => new
                {
                    profile_id = table.Column<Guid>(type: "uuid", nullable: false),
                    permission = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_profile_permission", x => new { x.profile_id, x.permission });
                    table.ForeignKey(
                        name: "fk_profile_permission_profiles_profile_id",
                        column: x => x.profile_id,
                        principalTable: "profile",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "tenant_user",
                columns: table => new
                {
                    login = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    email = table.Column<string>(type: "character varying(320)", maxLength: 320, nullable: true),
                    active_profile_id = table.Column<Guid>(type: "uuid", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    last_seen_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    sign_in_administrator = table.Column<bool>(type: "boolean", nullable: false),
                    assignment_version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_tenant_user", x => x.login);
                    table.ForeignKey(
                        name: "fk_tenant_user_profile_active_profile_id",
                        column: x => x.active_profile_id,
                        principalTable: "profile",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "user_profile",
                columns: table => new
                {
                    login = table.Column<string>(type: "character varying(200)", nullable: false),
                    profile_id = table.Column<Guid>(type: "uuid", nullable: false),
                    assigned_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    assigned_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_user_profile", x => new { x.login, x.profile_id });
                    table.ForeignKey(
                        name: "fk_user_profile_profile_profile_id",
                        column: x => x.profile_id,
                        principalTable: "profile",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_user_profile_tenant_user_login",
                        column: x => x.login,
                        principalTable: "tenant_user",
                        principalColumn: "login",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_access_change_occurred_at",
                table: "access_change",
                column: "occurred_at");

            migrationBuilder.CreateIndex(
                name: "ix_profile_built_in_key",
                table: "profile",
                column: "built_in_key",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_profile_default_slot",
                table: "profile",
                column: "default_slot",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_profile_name_key",
                table: "profile",
                column: "name_key",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_tenant_user_active_profile_id",
                table: "tenant_user",
                column: "active_profile_id");

            migrationBuilder.CreateIndex(
                name: "ix_user_profile_profile_id",
                table: "user_profile",
                column: "profile_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "access_change");

            migrationBuilder.DropTable(
                name: "profile_permission");

            migrationBuilder.DropTable(
                name: "user_profile");

            migrationBuilder.DropTable(
                name: "tenant_user");

            migrationBuilder.DropTable(
                name: "profile");
        }
    }
}
