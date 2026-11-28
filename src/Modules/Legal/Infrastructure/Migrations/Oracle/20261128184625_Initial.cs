using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.Legal.Infrastructure.Migrations.Oracle;

/// <inheritdoc />
public partial class Initial : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "COUNTER",
            columns: table => new
            {
                COUNTER_KEY = table.Column<string>(type: "NVARCHAR2(100)", maxLength: 100, nullable: false),
                COUNTER_VALUE = table.Column<long>(type: "NUMBER(19)", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_COUNTER", x => x.COUNTER_KEY);
            });

        migrationBuilder.CreateTable(
            name: "PERSON",
            columns: table => new
            {
                ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                KIND = table.Column<string>(type: "NVARCHAR2(20)", maxLength: 20, nullable: false),
                NAME = table.Column<string>(type: "NVARCHAR2(255)", maxLength: 255, nullable: false),
                TRADE_NAME = table.Column<string>(type: "NVARCHAR2(200)", maxLength: 200, nullable: true),
                TAX_ID = table.Column<string>(type: "NVARCHAR2(14)", maxLength: 14, nullable: true),
                STATE_REGISTRATION = table.Column<string>(type: "NVARCHAR2(30)", maxLength: 30, nullable: true),
                MUNICIPAL_REGISTRATION = table.Column<string>(type: "NVARCHAR2(30)", maxLength: 30, nullable: true),
                EMAIL = table.Column<string>(type: "NVARCHAR2(200)", maxLength: 200, nullable: true),
                PHONE = table.Column<string>(type: "NVARCHAR2(60)", maxLength: 60, nullable: true),
                CREATED_BY = table.Column<string>(type: "NVARCHAR2(200)", maxLength: 200, nullable: false),
                CREATED_AT = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: false),
                UPDATED_BY = table.Column<string>(type: "NVARCHAR2(200)", maxLength: 200, nullable: false),
                UPDATED_AT = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: false),
                VERSION = table.Column<int>(type: "NUMBER(10)", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_PERSON", x => x.ID);
            });

        migrationBuilder.CreateTable(
            name: "STATUS_CHANGE",
            columns: table => new
            {
                ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                ENTITY_TYPE = table.Column<string>(type: "NVARCHAR2(20)", maxLength: 20, nullable: false),
                ENTITY_ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                KIND = table.Column<string>(type: "NVARCHAR2(40)", maxLength: 40, nullable: false),
                REASON = table.Column<string>(type: "NVARCHAR2(2000)", maxLength: 2000, nullable: false),
                CHANGED_BY = table.Column<string>(type: "NVARCHAR2(200)", maxLength: 200, nullable: false),
                CHANGED_AT = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_STATUS_CHANGE", x => x.ID);
            });

        migrationBuilder.CreateTable(
            name: "CLIENT",
            columns: table => new
            {
                ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                CODE = table.Column<string>(type: "NVARCHAR2(50)", maxLength: 50, nullable: false),
                PERSON_ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                STAGE = table.Column<string>(type: "NVARCHAR2(20)", maxLength: 20, nullable: false),
                STATUS = table.Column<string>(type: "NVARCHAR2(20)", maxLength: 20, nullable: false),
                OPENED_ON = table.Column<string>(type: "NVARCHAR2(10)", nullable: false),
                CLOSED_ON = table.Column<string>(type: "NVARCHAR2(10)", nullable: true),
                ACCEPTS_NEW_MATTERS = table.Column<bool>(type: "NUMBER(1)", nullable: false),
                CONFIDENTIAL = table.Column<bool>(type: "NUMBER(1)", nullable: false),
                NOTES = table.Column<string>(type: "NCLOB", maxLength: 10000, nullable: true),
                CUSTOM_FIELDS = table.Column<string>(type: "CLOB", nullable: false),
                CREATED_BY = table.Column<string>(type: "NVARCHAR2(200)", maxLength: 200, nullable: false),
                CREATED_AT = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: false),
                UPDATED_BY = table.Column<string>(type: "NVARCHAR2(200)", maxLength: 200, nullable: false),
                UPDATED_AT = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: false),
                VERSION = table.Column<int>(type: "NUMBER(10)", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_CLIENT", x => x.ID);
                table.CheckConstraint("CK_CLIENT_CUSTOM_FIELDS", "CUSTOM_FIELDS IS JSON");
                table.ForeignKey(
                    name: "FK_CLIENT_PERSON_PERSON_ID",
                    column: x => x.PERSON_ID,
                    principalTable: "PERSON",
                    principalColumn: "ID",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "PERSON_ADDRESS",
            columns: table => new
            {
                ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                STREET = table.Column<string>(type: "NVARCHAR2(300)", maxLength: 300, nullable: false),
                STREET_NUMBER = table.Column<string>(type: "NVARCHAR2(20)", maxLength: 20, nullable: true),
                COMPLEMENT = table.Column<string>(type: "NVARCHAR2(100)", maxLength: 100, nullable: true),
                DISTRICT = table.Column<string>(type: "NVARCHAR2(100)", maxLength: 100, nullable: true),
                POSTAL_CODE = table.Column<string>(type: "NVARCHAR2(20)", maxLength: 20, nullable: true),
                CITY = table.Column<string>(type: "NVARCHAR2(100)", maxLength: 100, nullable: true),
                STATE = table.Column<string>(type: "NVARCHAR2(60)", maxLength: 60, nullable: true),
                COUNTRY = table.Column<string>(type: "NVARCHAR2(2)", maxLength: 2, nullable: false),
                MAIN = table.Column<bool>(type: "NUMBER(1)", nullable: false),
                PERSON_ID = table.Column<Guid>(type: "RAW(16)", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_PERSON_ADDRESS", x => x.ID);
                table.ForeignKey(
                    name: "FK_PERSON_ADDRESS_PERSON_PERSON_ID",
                    column: x => x.PERSON_ID,
                    principalTable: "PERSON",
                    principalColumn: "ID",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "MATTER",
            columns: table => new
            {
                ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                CLIENT_ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                MATTER_NUMBER = table.Column<string>(type: "NVARCHAR2(50)", maxLength: 50, nullable: false),
                TITLE = table.Column<string>(type: "NVARCHAR2(200)", maxLength: 200, nullable: false),
                NORMALIZED_TITLE = table.Column<string>(type: "NVARCHAR2(200)", maxLength: 200, nullable: false),
                DESCRIPTION = table.Column<string>(type: "NCLOB", maxLength: 10000, nullable: true),
                PARENT_MATTER_ID = table.Column<Guid>(type: "RAW(16)", nullable: true),
                STATUS = table.Column<string>(type: "NVARCHAR2(20)", maxLength: 20, nullable: false),
                OPENED_ON = table.Column<string>(type: "NVARCHAR2(10)", nullable: false),
                CLOSED_ON = table.Column<string>(type: "NVARCHAR2(10)", nullable: true),
                TIME_ENTRIES_BLOCKED = table.Column<bool>(type: "NUMBER(1)", nullable: false),
                EXPENSES_BLOCKED = table.Column<bool>(type: "NUMBER(1)", nullable: false),
                ACTIVE = table.Column<bool>(type: "NUMBER(1)", nullable: false),
                CONFIDENTIAL = table.Column<bool>(type: "NUMBER(1)", nullable: false),
                CUSTOM_FIELDS = table.Column<string>(type: "CLOB", nullable: false),
                CREATED_BY = table.Column<string>(type: "NVARCHAR2(200)", maxLength: 200, nullable: false),
                CREATED_AT = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: false),
                UPDATED_BY = table.Column<string>(type: "NVARCHAR2(200)", maxLength: 200, nullable: false),
                UPDATED_AT = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: false),
                VERSION = table.Column<int>(type: "NUMBER(10)", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_MATTER", x => x.ID);
                table.CheckConstraint("CK_MATTER_CUSTOM_FIELDS", "CUSTOM_FIELDS IS JSON");
                table.ForeignKey(
                    name: "FK_MATTER_CLIENT_CLIENT_ID",
                    column: x => x.CLIENT_ID,
                    principalTable: "CLIENT",
                    principalColumn: "ID",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_MATTER_MATTER_PARENT_MATTER_ID",
                    column: x => x.PARENT_MATTER_ID,
                    principalTable: "MATTER",
                    principalColumn: "ID",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "MATTER_PAYOR",
            columns: table => new
            {
                ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                PERSON_ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                ADDRESS_ID = table.Column<Guid>(type: "RAW(16)", nullable: true),
                SHARE_PERCENT = table.Column<decimal>(type: "DECIMAL(5,2)", precision: 5, scale: 2, nullable: false),
                MATTER_ID = table.Column<Guid>(type: "RAW(16)", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_MATTER_PAYOR", x => x.ID);
                table.ForeignKey(
                    name: "FK_MATTER_PAYOR_MATTER_MATTER_ID",
                    column: x => x.MATTER_ID,
                    principalTable: "MATTER",
                    principalColumn: "ID",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_MATTER_PAYOR_PERSON_PERSON_ID",
                    column: x => x.PERSON_ID,
                    principalTable: "PERSON",
                    principalColumn: "ID",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "IX_CLIENT_CODE",
            table: "CLIENT",
            column: "CODE",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_CLIENT_PERSON_ID",
            table: "CLIENT",
            column: "PERSON_ID");

        migrationBuilder.CreateIndex(
            name: "IX_MATTER_CLIENT_ID_MATTER_NUMBER",
            table: "MATTER",
            columns: new[] { "CLIENT_ID", "MATTER_NUMBER" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_MATTER_CLIENT_ID_NORMALIZED_TITLE",
            table: "MATTER",
            columns: new[] { "CLIENT_ID", "NORMALIZED_TITLE" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_MATTER_PARENT_MATTER_ID",
            table: "MATTER",
            column: "PARENT_MATTER_ID");

        migrationBuilder.CreateIndex(
            name: "IX_MATTER_PAYOR_MATTER_ID",
            table: "MATTER_PAYOR",
            column: "MATTER_ID");

        migrationBuilder.CreateIndex(
            name: "IX_MATTER_PAYOR_PERSON_ID",
            table: "MATTER_PAYOR",
            column: "PERSON_ID");

        migrationBuilder.CreateIndex(
            name: "IX_PERSON_TAX_ID",
            table: "PERSON",
            column: "TAX_ID",
            unique: true,
            filter: "\"TAX_ID\" IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "IX_PERSON_ADDRESS_PERSON_ID",
            table: "PERSON_ADDRESS",
            column: "PERSON_ID");

        migrationBuilder.CreateIndex(
            name: "IX_STATUS_CHANGE_ENTITY_TYPE_ENTITY_ID_CHANGED_AT",
            table: "STATUS_CHANGE",
            columns: new[] { "ENTITY_TYPE", "ENTITY_ID", "CHANGED_AT" });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "COUNTER");

        migrationBuilder.DropTable(
            name: "MATTER_PAYOR");

        migrationBuilder.DropTable(
            name: "PERSON_ADDRESS");

        migrationBuilder.DropTable(
            name: "STATUS_CHANGE");

        migrationBuilder.DropTable(
            name: "MATTER");

        migrationBuilder.DropTable(
            name: "CLIENT");

        migrationBuilder.DropTable(
            name: "PERSON");
    }
}
