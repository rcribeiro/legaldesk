using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.Legal.Infrastructure.Migrations.Oracle;

/// <inheritdoc />
public partial class IntegrityForeignKeys : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {

        migrationBuilder.DropIndex(
            name: "IX_PERSON_ADDRESS_PERSON_ID",
            table: "PERSON_ADDRESS");

        migrationBuilder.CreateTable(
            name: "CLIENT_STATUS_CHANGE",
            columns: table => new
            {
                ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                CLIENT_ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                KIND = table.Column<string>(type: "NVARCHAR2(40)", maxLength: 40, nullable: false),
                REASON = table.Column<string>(type: "NVARCHAR2(2000)", maxLength: 2000, nullable: false),
                CHANGED_BY = table.Column<string>(type: "NVARCHAR2(200)", maxLength: 200, nullable: false),
                CHANGED_AT = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_CLIENT_STATUS_CHANGE", x => x.ID);
                table.CheckConstraint("CK_CLIENT_STATUS_CHANGE_KIND", "KIND IN ('Closed', 'Reopened', 'TimeEntriesBlocked', 'TimeEntriesUnblocked', 'ExpensesBlocked', 'ExpensesUnblocked', 'Deactivated', 'Reactivated')");
                table.ForeignKey(
                    name: "FK_CLIENT_STATUS_CHANGE_CLIENT_CLIENT_ID",
                    column: x => x.CLIENT_ID,
                    principalTable: "CLIENT",
                    principalColumn: "ID",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "MATTER_STATUS_CHANGE",
            columns: table => new
            {
                ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                MATTER_ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                KIND = table.Column<string>(type: "NVARCHAR2(40)", maxLength: 40, nullable: false),
                REASON = table.Column<string>(type: "NVARCHAR2(2000)", maxLength: 2000, nullable: false),
                CHANGED_BY = table.Column<string>(type: "NVARCHAR2(200)", maxLength: 200, nullable: false),
                CHANGED_AT = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_MATTER_STATUS_CHANGE", x => x.ID);
                table.CheckConstraint("CK_MATTER_STATUS_CHANGE_KIND", "KIND IN ('Closed', 'Reopened', 'TimeEntriesBlocked', 'TimeEntriesUnblocked', 'ExpensesBlocked', 'ExpensesUnblocked', 'Deactivated', 'Reactivated')");
                table.ForeignKey(
                    name: "FK_MATTER_STATUS_CHANGE_MATTER_MATTER_ID",
                    column: x => x.MATTER_ID,
                    principalTable: "MATTER",
                    principalColumn: "ID",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "IX_PERSON_ADDRESS_PERSON_ID_ID",
            table: "PERSON_ADDRESS",
            columns: new[] { "PERSON_ID", "ID" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_CLIENT_STATUS_CHANGE_CLIENT_ID_CHANGED_AT",
            table: "CLIENT_STATUS_CHANGE",
            columns: new[] { "CLIENT_ID", "CHANGED_AT" });

        migrationBuilder.CreateIndex(
            name: "IX_MATTER_STATUS_CHANGE_MATTER_ID_CHANGED_AT",
            table: "MATTER_STATUS_CHANGE",
            columns: new[] { "MATTER_ID", "CHANGED_AT" });

        // Keep the history: copy each record's status changes into its own table (ADR-0016: no polymorphic references).
        migrationBuilder.Sql("INSERT INTO CLIENT_STATUS_CHANGE (ID, CLIENT_ID, KIND, REASON, CHANGED_BY, CHANGED_AT) SELECT ID, ENTITY_ID, KIND, REASON, CHANGED_BY, CHANGED_AT FROM STATUS_CHANGE WHERE ENTITY_TYPE = 'client'");
        migrationBuilder.Sql("INSERT INTO MATTER_STATUS_CHANGE (ID, MATTER_ID, KIND, REASON, CHANGED_BY, CHANGED_AT) SELECT ID, ENTITY_ID, KIND, REASON, CHANGED_BY, CHANGED_AT FROM STATUS_CHANGE WHERE ENTITY_TYPE = 'matter'");
        migrationBuilder.DropTable(name: "STATUS_CHANGE");

        // A Payor's address must be one of that Payor's addresses. Oracle needs a UNIQUE constraint (not just an index) to
        // reference; deferred to commit, so a Pre-load that replaces addresses and Payors in one save never trips it.
        migrationBuilder.Sql("ALTER TABLE PERSON_ADDRESS ADD CONSTRAINT AK_PERSON_ADDRESS_PERSON_ID_ID UNIQUE (PERSON_ID, ID) USING INDEX IX_PERSON_ADDRESS_PERSON_ID_ID");
        migrationBuilder.Sql("ALTER TABLE MATTER_PAYOR ADD CONSTRAINT FK_MATTER_PAYOR_PERSON_ADDRESS FOREIGN KEY (PERSON_ID, ADDRESS_ID) REFERENCES PERSON_ADDRESS (PERSON_ID, ID) DEFERRABLE INITIALLY DEFERRED");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("ALTER TABLE MATTER_PAYOR DROP CONSTRAINT FK_MATTER_PAYOR_PERSON_ADDRESS");
        migrationBuilder.Sql("ALTER TABLE PERSON_ADDRESS DROP CONSTRAINT AK_PERSON_ADDRESS_PERSON_ID_ID KEEP INDEX");

        migrationBuilder.DropIndex(
            name: "IX_PERSON_ADDRESS_PERSON_ID_ID",
            table: "PERSON_ADDRESS");

        migrationBuilder.CreateTable(
            name: "STATUS_CHANGE",
            columns: table => new
            {
                ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                CHANGED_AT = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: false),
                CHANGED_BY = table.Column<string>(type: "NVARCHAR2(200)", maxLength: 200, nullable: false),
                ENTITY_ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                ENTITY_TYPE = table.Column<string>(type: "NVARCHAR2(20)", maxLength: 20, nullable: false),
                KIND = table.Column<string>(type: "NVARCHAR2(40)", maxLength: 40, nullable: false),
                REASON = table.Column<string>(type: "NVARCHAR2(2000)", maxLength: 2000, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_STATUS_CHANGE", x => x.ID);
                table.CheckConstraint("CK_STATUS_CHANGE_KIND", "KIND IN ('Closed', 'Reopened', 'TimeEntriesBlocked', 'TimeEntriesUnblocked', 'ExpensesBlocked', 'ExpensesUnblocked', 'Deactivated', 'Reactivated')");
            });

        migrationBuilder.CreateIndex(
            name: "IX_PERSON_ADDRESS_PERSON_ID",
            table: "PERSON_ADDRESS",
            column: "PERSON_ID");

        migrationBuilder.CreateIndex(
            name: "IX_STATUS_CHANGE_ENTITY_TYPE_ENTITY_ID_CHANGED_AT",
            table: "STATUS_CHANGE",
            columns: new[] { "ENTITY_TYPE", "ENTITY_ID", "CHANGED_AT" });

        migrationBuilder.Sql("INSERT INTO STATUS_CHANGE (ID, ENTITY_TYPE, ENTITY_ID, KIND, REASON, CHANGED_BY, CHANGED_AT) SELECT ID, 'client', CLIENT_ID, KIND, REASON, CHANGED_BY, CHANGED_AT FROM CLIENT_STATUS_CHANGE");
        migrationBuilder.Sql("INSERT INTO STATUS_CHANGE (ID, ENTITY_TYPE, ENTITY_ID, KIND, REASON, CHANGED_BY, CHANGED_AT) SELECT ID, 'matter', MATTER_ID, KIND, REASON, CHANGED_BY, CHANGED_AT FROM MATTER_STATUS_CHANGE");
        migrationBuilder.DropTable(
            name: "CLIENT_STATUS_CHANGE");

        migrationBuilder.DropTable(
            name: "MATTER_STATUS_CHANGE");
    }
}
