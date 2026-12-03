using LegalDesk.Platform.Tenancy.Contracts;

namespace LegalDesk.Modules.Billing.Domain;

/// <summary>
/// What an instruction or invoice text is about (docs/specs/prebill-review.md §3.7): LegalDesk 12 <c>FAT_PREFATURA_INSTRUCAO</c>'s five
/// levels (<c>PreFaturaInstrucao.cs:45-102</c>).
/// </summary>
[System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter<PrebillInstructionLevel>))]
public enum PrebillInstructionLevel
{
    /// <summary>The whole Pre-bill.</summary>
    Prebill,

    /// <summary>One Matter section.</summary>
    Matter,

    /// <summary>One Time Entry line, by its source (the entry), so it follows the entry.</summary>
    Line,

    /// <summary>One Payor of the snapshot, by its position.</summary>
    Payor,

    /// <summary>One Fixed-fee Instalment line, by its source (the instalment).</summary>
    Instalment,
}

/// <summary>What the text is for (spec §3.7).</summary>
[System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter<PrebillInstructionKind>))]
public enum PrebillInstructionKind
{
    /// <summary><i>Instrução ao faturamento</i>: internal, read by the billing team; any number per target.</summary>
    Instruction,

    /// <summary><i>Texto da fatura</i> (LegalDesk 12 and SISJURI "redação"): printed on the Invoice; one per Pre-bill and one per section.</summary>
    InvoiceText,

    /// <summary><i>Frase de serviço</i> (LegalDesk 12 <c>FraseServico</c>): read by the Service Tax Invoice slice; one per Pre-bill and one per section.</summary>
    ServicePhrase,
}

/// <summary>
/// An instruction or invoice text on a Pre-bill (spec §3.7). Texts that print (<see cref="PrebillInstructionKind.InvoiceText"/>,
/// <see cref="PrebillInstructionKind.ServicePhrase"/>) exist only at Pre-bill and Matter level, at most one per target: the unique
/// <see cref="TextKey"/> says so on both databases (a single nullable column, so instructions, which leave it null, never collide).
/// A line instruction keeps the line's id (cascade: it goes with the line) and its source, so a regenerated Pre-bill can find the entry
/// again. Never holds an amount.
/// </summary>
public sealed class PrebillInstruction : IVersioned
{
    public const int TextMaxLength = 4000;

    private PrebillInstruction()
    {
        Text = CreatedBy = "";
    }

    public Guid Id { get; private set; }
    public Guid PrebillId { get; private set; }
    public PrebillInstructionLevel Level { get; private set; }
    public PrebillInstructionKind Kind { get; private set; }

    /// <summary>The section (Matter, line and instalment levels).</summary>
    public Guid? SectionId { get; private set; }

    public Guid? MatterId { get; private set; }

    /// <summary>The line (line and instalment levels).</summary>
    public Guid? LineId { get; private set; }

    /// <summary>The line's Time Entry or Fixed-fee Instalment.</summary>
    public Guid? SourceId { get; private set; }

    /// <summary>The Payor's position in the snapshot (Payor level).</summary>
    public int? PayorPosition { get; private set; }

    public string Text { get; private set; }

    /// <summary>For a text that prints: "{prebill}:{kind}:{matter or -}", unique. Null for instructions.</summary>
    public string? TextKey { get; private set; }

    /// <summary>The <c>Idempotency-Key</c> of the request that created it, prefixed by the Pre-bill (unique; null when none was sent).</summary>
    public string? RequestKey { get; private set; }

    public string CreatedBy { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public string? EditedBy { get; private set; }
    public DateTimeOffset? EditedAt { get; private set; }
    public int Version { get; private set; }

    void IVersioned.IncrementVersion() => Version++;

    /// <summary>Whether this kind prints, so it is one per target and only at Pre-bill or Matter level.</summary>
    public static bool Prints(PrebillInstructionKind kind) => kind != PrebillInstructionKind.Instruction;

    public static string? KeyFor(Guid prebillId, PrebillInstructionKind kind, Guid? matterId) =>
        Prints(kind) ? $"{prebillId:N}:{kind}:{(matterId is { } m ? m.ToString("N") : "-")}" : null;

    internal static PrebillInstruction Create(
        Guid prebillId, PrebillInstructionLevel level, PrebillInstructionKind kind, Guid? sectionId, Guid? matterId, Guid? lineId, Guid? sourceId,
        int? payorPosition, string text, string? requestKey, string user, DateTimeOffset now) => new()
        {
            Id = Guid.CreateVersion7(now),
            PrebillId = prebillId,
            Level = level,
            Kind = kind,
            SectionId = sectionId,
            MatterId = matterId,
            LineId = lineId,
            SourceId = sourceId,
            PayorPosition = payorPosition,
            Text = text,
            TextKey = KeyFor(prebillId, kind, matterId),
            RequestKey = requestKey,
            CreatedBy = user,
            CreatedAt = now,
            Version = 1,
        };

    internal void Edit(string text, string user, DateTimeOffset now)
    {
        Text = text;
        EditedBy = user;
        EditedAt = now;
    }
}
