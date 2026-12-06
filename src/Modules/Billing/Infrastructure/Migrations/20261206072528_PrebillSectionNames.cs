using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.Billing.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class PrebillSectionNames : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "client_code",
                table: "prebill_matter",
                type: "character varying(120)",
                maxLength: 120,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "client_id",
                table: "prebill_matter",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "client_name",
                table: "prebill_matter",
                type: "character varying(255)",
                maxLength: 255,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "matter_code",
                table: "prebill_matter",
                type: "character varying(120)",
                maxLength: 120,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "matter_title",
                table: "prebill_matter",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "responsible_partner_id",
                table: "prebill_matter",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "responsible_partner_name",
                table: "prebill_matter",
                type: "character varying(255)",
                maxLength: 255,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "reviewer_name",
                table: "prebill_matter",
                type: "character varying(255)",
                maxLength: 255,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "section_names",
                table: "prebill",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateIndex(
                name: "ix_prebill_matter_client_id",
                table: "prebill_matter",
                column: "client_id");

            migrationBuilder.CreateIndex(
                name: "ix_prebill_matter_responsible_partner_id",
                table: "prebill_matter",
                column: "responsible_partner_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_prebill_matter_client_id",
                table: "prebill_matter");

            migrationBuilder.DropIndex(
                name: "ix_prebill_matter_responsible_partner_id",
                table: "prebill_matter");

            migrationBuilder.DropColumn(
                name: "client_code",
                table: "prebill_matter");

            migrationBuilder.DropColumn(
                name: "client_id",
                table: "prebill_matter");

            migrationBuilder.DropColumn(
                name: "client_name",
                table: "prebill_matter");

            migrationBuilder.DropColumn(
                name: "matter_code",
                table: "prebill_matter");

            migrationBuilder.DropColumn(
                name: "matter_title",
                table: "prebill_matter");

            migrationBuilder.DropColumn(
                name: "responsible_partner_id",
                table: "prebill_matter");

            migrationBuilder.DropColumn(
                name: "responsible_partner_name",
                table: "prebill_matter");

            migrationBuilder.DropColumn(
                name: "reviewer_name",
                table: "prebill_matter");

            migrationBuilder.DropColumn(
                name: "section_names",
                table: "prebill");
        }
    }
}
