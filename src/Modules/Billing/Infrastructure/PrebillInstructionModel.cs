using LegalDesk.Modules.Billing.Domain;
using LegalDesk.Platform.Tenancy.Contracts;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Modules.Billing.Infrastructure;

/// <summary>
/// <c>prebill_instruction</c> (docs/specs/prebill-review.md §3.7, §4: 0-3 per line, ≤ 5,000 per Pre-bill). Foreign keys to the Pre-bill,
/// its section and its line, each cascading, so an instruction never outlives what it is about. Reads are by Pre-bill or by section in
/// id order (keyset), and "has an instruction" by line.
/// </summary>
internal static class PrebillInstructionModel
{
    public static void Configure(ModelBuilder modelBuilder, DbContext context)
    {
        var instruction = modelBuilder.Entity<PrebillInstruction>();
        instruction.ToTable(context.PortableTable("prebill_instruction"), t =>
        {
            t.HasAllowedValues<PrebillInstructionLevel>(context, "instruction_level"); // LEVEL is reserved on Oracle
            t.HasAllowedValues<PrebillInstructionKind>(context, "kind");
        });
        instruction.Property(i => i.Id).ValueGeneratedNever();
        instruction.Property(i => i.Level).HasConversion<string>().HasMaxLength(20).HasPortableName(context, "instruction_level");
        instruction.Property(i => i.Kind).HasConversion<string>().HasMaxLength(20);
        instruction.Property(i => i.Text).HasMaxLength(PrebillInstruction.TextMaxLength).HasPortableName(context, "instruction_text");
        instruction.Property(i => i.TextKey).HasMaxLength(100);
        instruction.Property(i => i.RequestKey).HasMaxLength(400);
        instruction.Property(i => i.CreatedBy).HasMaxLength(200);
        instruction.Property(i => i.EditedBy).HasMaxLength(200);
        instruction.Property(i => i.Version).IsConcurrencyToken();
        instruction.HasOne<Prebill>().WithMany().HasForeignKey(i => i.PrebillId).OnDelete(DeleteBehavior.Cascade);
        instruction.HasOne<PrebillMatter>().WithMany().HasForeignKey(i => i.SectionId).OnDelete(DeleteBehavior.Cascade);
        instruction.HasOne<PrebillLine>().WithMany().HasForeignKey(i => i.LineId).OnDelete(DeleteBehavior.Cascade);
        instruction.HasIndex(i => new { i.PrebillId, i.CreatedAt, i.Id }); // the Pre-bill's list, by keyset
        instruction.HasIndex(i => new { i.SectionId, i.CreatedAt, i.Id }); // a section's list, by keyset
        instruction.HasIndex(i => i.LineId); // the line's icon and "has an instruction"
        instruction.HasIndex(i => i.TextKey).IsUnique(); // one invoice text / service phrase per target; NULLs never collide
        instruction.HasIndex(i => i.RequestKey).IsUnique(); // a retried POST answers what it created
    }
}
