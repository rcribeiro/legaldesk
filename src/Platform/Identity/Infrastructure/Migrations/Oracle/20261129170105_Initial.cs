using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Platform.Identity.Infrastructure.Migrations.Oracle;

/// <inheritdoc />
public partial class Initial : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "ACCESS_CHANGE",
            columns: table => new
            {
                ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                OCCURRED_AT = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: false),
                CHANGED_BY = table.Column<string>(type: "NVARCHAR2(200)", maxLength: 200, nullable: false),
                KIND = table.Column<string>(type: "NVARCHAR2(40)", maxLength: 40, nullable: false),
                PROFILE_ID = table.Column<Guid>(type: "RAW(16)", nullable: true),
                PROFILE_NAME = table.Column<string>(type: "NVARCHAR2(100)", maxLength: 100, nullable: true),
                LOGIN = table.Column<string>(type: "NVARCHAR2(200)", maxLength: 200, nullable: true),
                DETAIL = table.Column<string>(type: "NCLOB", maxLength: 4000, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ACCESS_CHANGE", x => x.ID);
                table.CheckConstraint("CK_ACCESS_CHANGE_KIND", "KIND IN ('ProfileCreated', 'ProfileChanged', 'ProfileDeleted', 'UserProfilesChanged', 'ActiveProfileSwitched')");
            });

        migrationBuilder.CreateTable(
            name: "PROFILE",
            columns: table => new
            {
                ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                BUILT_IN_KEY = table.Column<string>(type: "NVARCHAR2(40)", maxLength: 40, nullable: true),
                NAME = table.Column<string>(type: "NVARCHAR2(100)", maxLength: 100, nullable: false),
                NAME_KEY = table.Column<string>(type: "NVARCHAR2(100)", maxLength: 100, nullable: false),
                DESCRIPTION = table.Column<string>(type: "NVARCHAR2(500)", maxLength: 500, nullable: true),
                DEFAULT_SLOT = table.Column<string>(type: "NVARCHAR2(10)", maxLength: 10, nullable: true),
                ALL_PERMISSIONS = table.Column<bool>(type: "NUMBER(1)", nullable: false),
                CREATED_BY = table.Column<string>(type: "NVARCHAR2(200)", maxLength: 200, nullable: false),
                CREATED_AT = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: false),
                UPDATED_BY = table.Column<string>(type: "NVARCHAR2(200)", maxLength: 200, nullable: false),
                UPDATED_AT = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: false),
                VERSION = table.Column<int>(type: "NUMBER(10)", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_PROFILE", x => x.ID);
            });

        migrationBuilder.CreateTable(
            name: "PROFILE_PERMISSION",
            columns: table => new
            {
                PROFILE_ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                PERMISSION = table.Column<string>(type: "NVARCHAR2(80)", maxLength: 80, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_PROFILE_PERMISSION", x => new { x.PROFILE_ID, x.PERMISSION });
                table.ForeignKey(
                    name: "FK_PROFILE_PERMISSION_PROFILES_PROFILE_ID",
                    column: x => x.PROFILE_ID,
                    principalTable: "PROFILE",
                    principalColumn: "ID",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "TENANT_USER",
            columns: table => new
            {
                LOGIN = table.Column<string>(type: "NVARCHAR2(200)", maxLength: 200, nullable: false),
                NAME = table.Column<string>(type: "NVARCHAR2(200)", maxLength: 200, nullable: true),
                EMAIL = table.Column<string>(type: "NVARCHAR2(320)", maxLength: 320, nullable: true),
                ACTIVE_PROFILE_ID = table.Column<Guid>(type: "RAW(16)", nullable: true),
                CREATED_AT = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: false),
                LAST_SEEN_AT = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: true),
                SIGN_IN_ADMINISTRATOR = table.Column<bool>(type: "NUMBER(1)", nullable: false),
                ASSIGNMENT_VERSION = table.Column<int>(type: "NUMBER(10)", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_TENANT_USER", x => x.LOGIN);
                table.ForeignKey(
                    name: "FK_TENANT_USER_PROFILE_ACTIVE_PROFILE_ID",
                    column: x => x.ACTIVE_PROFILE_ID,
                    principalTable: "PROFILE",
                    principalColumn: "ID",
                    onDelete: ReferentialAction.SetNull);
            });

        migrationBuilder.CreateTable(
            name: "USER_PROFILE",
            columns: table => new
            {
                LOGIN = table.Column<string>(type: "NVARCHAR2(200)", nullable: false),
                PROFILE_ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                ASSIGNED_BY = table.Column<string>(type: "NVARCHAR2(200)", maxLength: 200, nullable: false),
                ASSIGNED_AT = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_USER_PROFILE", x => new { x.LOGIN, x.PROFILE_ID });
                table.ForeignKey(
                    name: "FK_USER_PROFILE_PROFILE_PROFILE_ID",
                    column: x => x.PROFILE_ID,
                    principalTable: "PROFILE",
                    principalColumn: "ID",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_USER_PROFILE_TENANT_USER_LOGIN",
                    column: x => x.LOGIN,
                    principalTable: "TENANT_USER",
                    principalColumn: "LOGIN",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_ACCESS_CHANGE_OCCURRED_AT",
            table: "ACCESS_CHANGE",
            column: "OCCURRED_AT");

        migrationBuilder.CreateIndex(
            name: "IX_PROFILE_BUILT_IN_KEY",
            table: "PROFILE",
            column: "BUILT_IN_KEY",
            unique: true,
            filter: "\"BUILT_IN_KEY\" IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "IX_PROFILE_DEFAULT_SLOT",
            table: "PROFILE",
            column: "DEFAULT_SLOT",
            unique: true,
            filter: "\"DEFAULT_SLOT\" IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "IX_PROFILE_NAME_KEY",
            table: "PROFILE",
            column: "NAME_KEY",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_TENANT_USER_ACTIVE_PROFILE_ID",
            table: "TENANT_USER",
            column: "ACTIVE_PROFILE_ID");

        migrationBuilder.CreateIndex(
            name: "IX_USER_PROFILE_PROFILE_ID",
            table: "USER_PROFILE",
            column: "PROFILE_ID");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "ACCESS_CHANGE");

        migrationBuilder.DropTable(
            name: "PROFILE_PERMISSION");

        migrationBuilder.DropTable(
            name: "USER_PROFILE");

        migrationBuilder.DropTable(
            name: "TENANT_USER");

        migrationBuilder.DropTable(
            name: "PROFILE");
    }
}
