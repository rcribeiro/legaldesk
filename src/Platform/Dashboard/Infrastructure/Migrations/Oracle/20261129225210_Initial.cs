using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Platform.Dashboard.Infrastructure.Migrations.Oracle;

/// <inheritdoc />
public partial class Initial : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "HOME_DASHBOARD_LAYOUT",
            columns: table => new
            {
                ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                USER_LOGIN = table.Column<string>(type: "NVARCHAR2(200)", maxLength: 200, nullable: false),
                PROFILE_ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                WIDGETS = table.Column<string>(type: "CLOB", nullable: false),
                CREATED_BY = table.Column<string>(type: "NVARCHAR2(200)", maxLength: 200, nullable: false),
                CREATED_AT = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: false),
                UPDATED_BY = table.Column<string>(type: "NVARCHAR2(200)", maxLength: 200, nullable: false),
                UPDATED_AT = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: false),
                VERSION = table.Column<int>(type: "NUMBER(10)", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_HOME_DASHBOARD_LAYOUT", x => x.ID);
                table.CheckConstraint("CK_HOME_DASHBOARD_LAYOUT_WIDGETS", "WIDGETS IS JSON");
            });

        migrationBuilder.CreateIndex(
            name: "IX_HOME_DASHBOARD_LAYOUT_USER_LOGIN_PROFILE_ID",
            table: "HOME_DASHBOARD_LAYOUT",
            columns: new[] { "USER_LOGIN", "PROFILE_ID" },
            unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "HOME_DASHBOARD_LAYOUT");
    }
}
