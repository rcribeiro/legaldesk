using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.Billing.Infrastructure.Migrations
{
    /// <summary>The event of <i>Concluir e pedir segunda revisão</i> (docs/specs/prebill-review.md §3.2, owner decision 2026-12-04).</summary>
    public partial class PrebillSecondReview : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_PREBILL_EVENT_KIND",
                table: "prebill_event");

            migrationBuilder.AddCheckConstraint(
                name: "CK_PREBILL_EVENT_KIND",
                table: "prebill_event",
                sql: "kind IN ('Generated', 'ValuesChanged', 'Canceled', 'Instruction', 'SectionConcluded', 'SectionReopened', 'SectionReturned', 'ReviewerChanged', 'RolledUp', 'Edited', 'Forwarded', 'Recalled', 'ReturnedToReview', 'Issuing', 'DraftsIssued', 'IssueFailed', 'DraftsCanceled', 'SecondReviewRequested')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_PREBILL_EVENT_KIND",
                table: "prebill_event");

            migrationBuilder.AddCheckConstraint(
                name: "CK_PREBILL_EVENT_KIND",
                table: "prebill_event",
                sql: "kind IN ('Generated', 'ValuesChanged', 'Canceled', 'Instruction', 'SectionConcluded', 'SectionReopened', 'SectionReturned', 'ReviewerChanged', 'RolledUp', 'Edited', 'Forwarded', 'Recalled', 'ReturnedToReview', 'Issuing', 'DraftsIssued', 'IssueFailed', 'DraftsCanceled')");
        }
    }
}
