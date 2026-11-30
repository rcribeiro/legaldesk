using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Platform.Jobs.Infrastructure.Migrations.Oracle;

/// <inheritdoc />
public partial class JobsInitial : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "WORKER_JOB",
            columns: table => new
            {
                ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                KIND = table.Column<string>(type: "NVARCHAR2(60)", maxLength: 60, nullable: false),
                SUBJECT_ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                REQUESTED_BY = table.Column<string>(type: "NVARCHAR2(200)", maxLength: 200, nullable: false),
                STATE = table.Column<string>(type: "NVARCHAR2(20)", maxLength: 20, nullable: false),
                ATTEMPTS = table.Column<int>(type: "NUMBER(10)", nullable: false),
                QUEUED_AT = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: false),
                NEXT_ATTEMPT_AT = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: false),
                STARTED_AT = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: true),
                FINISHED_AT = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: true),
                LEASE_OWNER = table.Column<string>(type: "NVARCHAR2(200)", maxLength: 200, nullable: true),
                LEASE_TOKEN = table.Column<Guid>(type: "RAW(16)", nullable: true),
                LEASE_EXPIRES_AT = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: true),
                CANCEL_REQUESTED = table.Column<bool>(type: "NUMBER(1)", nullable: false),
                ERROR_CODE = table.Column<string>(type: "NVARCHAR2(60)", maxLength: 60, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_WORKER_JOB", x => x.ID);
                table.CheckConstraint("CK_WORKER_JOB_STATE", "STATE IN ('Queued', 'Running', 'Succeeded', 'Failed', 'Canceled')");
            });

        migrationBuilder.CreateIndex(
            name: "IX_WORKER_JOB_KIND_STATE",
            table: "WORKER_JOB",
            columns: new[] { "KIND", "STATE" });

        migrationBuilder.CreateIndex(
            name: "IX_WORKER_JOB_REQUESTED_BY_KIND_STATE",
            table: "WORKER_JOB",
            columns: new[] { "REQUESTED_BY", "KIND", "STATE" });

        migrationBuilder.CreateIndex(
            name: "IX_WORKER_JOB_STATE_NEXT_ATTEMPT_AT",
            table: "WORKER_JOB",
            columns: new[] { "STATE", "NEXT_ATTEMPT_AT" });

        migrationBuilder.CreateIndex(
            name: "IX_WORKER_JOB_SUBJECT_ID",
            table: "WORKER_JOB",
            column: "SUBJECT_ID");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "WORKER_JOB");
    }
}
