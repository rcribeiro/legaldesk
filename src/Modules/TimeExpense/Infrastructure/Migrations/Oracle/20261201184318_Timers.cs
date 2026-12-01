using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.TimeExpense.Infrastructure.Migrations.Oracle
{
    /// <inheritdoc />
    public partial class Timers : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "TIMER",
                columns: table => new
                {
                    ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                    OWNER = table.Column<string>(type: "NVARCHAR2(200)", maxLength: 200, nullable: false),
                    PROFESSIONAL_ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                    MATTER_ID = table.Column<Guid>(type: "RAW(16)", nullable: true),
                    ACTIVITY_TYPE_ID = table.Column<Guid>(type: "RAW(16)", nullable: true),
                    NARRATIVE = table.Column<string>(type: "NCLOB", maxLength: 4000, nullable: true),
                    NOTE = table.Column<string>(type: "NVARCHAR2(2000)", maxLength: 2000, nullable: true),
                    TITLE = table.Column<string>(type: "NVARCHAR2(100)", maxLength: 100, nullable: true),
                    WORKED_ON = table.Column<string>(type: "NVARCHAR2(10)", nullable: false),
                    ELAPSED_SECONDS = table.Column<long>(type: "NUMBER(19)", nullable: false),
                    RUNNING_SINCE = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: true),
                    RUNNING_OWNER = table.Column<string>(type: "NVARCHAR2(200)", maxLength: 200, nullable: true),
                    CREATED_AT = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: false),
                    UPDATED_AT = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: false),
                    LEGACY_SOURCE = table.Column<string>(type: "NVARCHAR2(60)", maxLength: 60, nullable: true),
                    LEGACY_ID = table.Column<string>(type: "NVARCHAR2(100)", maxLength: 100, nullable: true),
                    VERSION = table.Column<int>(type: "NUMBER(10)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TIMER", x => x.ID);
                    table.CheckConstraint("CK_TIMER_ELAPSED_SECONDS", "ELAPSED_SECONDS BETWEEN 0 AND 86400");
                    table.ForeignKey(
                        name: "FK_TIMER_ACTIVITY_TYPE_ACTIVITY_TYPE_ID",
                        column: x => x.ACTIVITY_TYPE_ID,
                        principalTable: "ACTIVITY_TYPE",
                        principalColumn: "ID",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_TIMER_PROFESSIONAL_PROFESSIONAL_ID",
                        column: x => x.PROFESSIONAL_ID,
                        principalTable: "PROFESSIONAL",
                        principalColumn: "ID",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_TIMER_ACTIVITY_TYPE_ID",
                table: "TIMER",
                column: "ACTIVITY_TYPE_ID");

            migrationBuilder.CreateIndex(
                name: "IX_TIMER_LEGACY_SOURCE_LEGACY_ID",
                table: "TIMER",
                columns: new[] { "LEGACY_SOURCE", "LEGACY_ID" },
                unique: true,
                filter: "\"LEGACY_SOURCE\" IS NOT NULL AND \"LEGACY_ID\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_TIMER_OWNER",
                table: "TIMER",
                column: "OWNER");

            migrationBuilder.CreateIndex(
                name: "IX_TIMER_PROFESSIONAL_ID",
                table: "TIMER",
                column: "PROFESSIONAL_ID");

            migrationBuilder.CreateIndex(
                name: "IX_TIMER_RUNNING_OWNER",
                table: "TIMER",
                column: "RUNNING_OWNER",
                unique: true,
                filter: "\"RUNNING_OWNER\" IS NOT NULL");

            // Legal's matter, registered earlier (ADR-0031).
            migrationBuilder.Sql("ALTER TABLE TIMER ADD CONSTRAINT FK_TIMER_MATTER FOREIGN KEY (MATTER_ID) REFERENCES MATTER (ID)");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("ALTER TABLE TIMER DROP CONSTRAINT FK_TIMER_MATTER");
            migrationBuilder.DropTable(
                name: "TIMER");
        }
    }
}
