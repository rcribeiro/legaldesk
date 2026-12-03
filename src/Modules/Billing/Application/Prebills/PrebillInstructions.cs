using System.Globalization;
using System.Text;
using System.Text.Json;
using LegalDesk.Modules.Billing.Domain;
using LegalDesk.Modules.Billing.Infrastructure;
using LegalDesk.Modules.Legal.Contracts;
using LegalDesk.Modules.TimeExpense.Contracts;
using LegalDesk.Platform.Identity.Contracts;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Modules.Billing.Application.Prebills;

/// <summary>
/// Instructions and invoice texts on a Pre-bill (docs/specs/prebill-review.md §3.7): at Pre-bill, Matter, line, Payor and instalment
/// level (LegalDesk 12 <c>FAT_PREFATURA_INSTRUCAO</c>), of three kinds: <i>Instrução ao faturamento</i> (internal), <i>Texto da
/// fatura</i> and <i>Frase de serviço</i> (stored now, printed by the Invoice slices). Each change is one Pre-bill event. Texts are
/// written only while the Pre-bill is in review; reads are keyset pages of 50 by creation.
/// <para>
/// Who writes (§3.7, §3.13): Pre-bill and Payor level need <c>prebills.review-edit</c>; Matter, line and instalment level, anyone who
/// may edit the section. Until Section Reviewers arrive (plan step 7), that is a <c>prebills.review-edit</c> holder too.
/// </para>
/// </summary>
internal sealed class PrebillInstructions(BillingDbContext db, IMatterDirectory matters, IPrebillItems items, BillingClock clock)
{
    public const int PageSizeMax = 50;

    /// <summary>Lines in one request (spec §3.4: ≤ 500 synchronous; a filter in the background arrives with plan step 11).</summary>
    public const int MaxLines = 500;

    /// <summary>The volume bound per Pre-bill (spec §4, <c>prebill_instruction</c>: ≤ 5,000 per Pre-bill).</summary>
    public const int MaxPerPrebill = 5000;

    /// <summary>What an event's detail keeps of a text: an excerpt, so "deleted" and "edited" still say what it said.</summary>
    public const int ExcerptLength = 300;

    public async Task<PrebillInstructionPage?> ListAsync(Guid id, PrebillInstructionQuery q, CancellationToken ct)
    {
        if (!await db.Prebills.AnyAsync(p => p.Id == id, ct))
        {
            return null;
        }

        var pageSize = Math.Clamp(q.PageSize, 1, PageSizeMax);
        var query = db.PrebillInstructions.AsNoTracking().Where(i => i.PrebillId == id);
        if (q.MatterId is { } matter)
        {
            var section = await db.PrebillMatters.AsNoTracking().Where(s => s.PrebillId == id && s.MatterId == matter).Select(s => (Guid?)s.Id).FirstOrDefaultAsync(ct);
            if (section is null)
            {
                return new PrebillInstructionPage([], null, pageSize);
            }

            query = db.PrebillInstructions.AsNoTracking().Where(i => i.SectionId == section); // the (section_id, created_at, id) index
        }

        if (q.LineId is { } line)
        {
            query = query.Where(i => i.LineId == line);
        }

        if (q.Level is { } level)
        {
            query = query.Where(i => i.Level == level);
        }

        if (q.Kind is { } kind)
        {
            query = query.Where(i => i.Kind == kind);
        }

        if (Cursor.Parse(q.After) is { } c)
        {
            query = query.Where(i => i.CreatedAt > c.At || (i.CreatedAt == c.At && i.Id.CompareTo(c.Id) > 0));
        }

        var rows = await query.OrderBy(i => i.CreatedAt).ThenBy(i => i.Id).Take(pageSize + 1).ToListAsync(ct);
        var page = rows.Take(pageSize).ToList();
        var next = rows.Count > pageSize ? new Cursor(page[^1].CreatedAt, page[^1].Id).ToString() : null;
        return new PrebillInstructionPage(await ViewsAsync(page, ct), next, pageSize);
    }

    /// <summary>
    /// Adds one instruction or text, or one per line for <see cref="CreateInstruction.LineIds"/> (≤ 500). A retried request with the same
    /// <paramref name="requestKey"/> answers what the first one created. A text that prints exists once per target: a second is a conflict
    /// (<c>text-exists</c>, its id in the message), so the screen edits the one there.
    /// </summary>
    public async Task<Outcome<IReadOnlyList<PrebillInstructionView>>> CreateAsync(Guid id, CreateInstruction request, string? requestKey, Actor actor, CancellationToken ct)
    {
        var prebill = await db.Prebills.AsNoTracking().Where(p => p.Id == id).Select(p => new { p.Id, p.State, p.Version, p.Snapshot }).FirstOrDefaultAsync(ct);
        if (prebill is null)
        {
            return Outcome<IReadOnlyList<PrebillInstructionView>>.Missing();
        }

        var key = requestKey is null ? null : $"{id:N}:{requestKey}";
        if (key is not null && await RetriedAsync(key, ct) is { Count: > 0 } done)
        {
            return Outcome<IReadOnlyList<PrebillInstructionView>>.Ok(await ViewsAsync(done, ct));
        }

        if (prebill.State != PrebillState.InReview)
        {
            return NotInReview<IReadOnlyList<PrebillInstructionView>>();
        }

        if (TextProblem(request.Text, out var text) is { } bad)
        {
            return Outcome<IReadOnlyList<PrebillInstructionView>>.Invalid([bad]);
        }

        var level = request.Level ?? PrebillInstructionLevel.Prebill;
        var kind = request.Kind ?? PrebillInstructionKind.Instruction;
        if (PrebillInstruction.Prints(kind) && level is not (PrebillInstructionLevel.Prebill or PrebillInstructionLevel.Matter))
        {
            return Outcome<IReadOnlyList<PrebillInstructionView>>.Invalid("level", "level-not-allowed", "Invoice texts and service phrases belong to the Pre-bill or a Matter.");
        }

        var now = clock.Now;
        var created = new List<PrebillInstruction>();
        var detail = new Dictionary<string, object?> { ["action"] = "added", ["level"] = level.ToString(), ["kind"] = kind.ToString() };
        switch (level)
        {
            case PrebillInstructionLevel.Prebill:
                if (!actor.Can(Permissions.PrebillsReviewEdit))
                {
                    return Outcome<IReadOnlyList<PrebillInstructionView>>.Forbid();
                }

                created.Add(PrebillInstruction.Create(id, level, kind, null, null, null, null, null, text, key, actor.Login, now));
                break;

            case PrebillInstructionLevel.Payor:
                if (!actor.Can(Permissions.PrebillsReviewEdit))
                {
                    return Outcome<IReadOnlyList<PrebillInstructionView>>.Forbid();
                }

                if (request.PayorPosition is not { } position || !PayorPositions(prebill.Snapshot).Contains(position))
                {
                    return Outcome<IReadOnlyList<PrebillInstructionView>>.Invalid("payorPosition", "payor-not-on-prebill", "Choose a Payor of this Pre-bill.");
                }

                created.Add(PrebillInstruction.Create(id, level, kind, null, null, null, null, position, text, key, actor.Login, now));
                detail["payor"] = position;
                break;

            case PrebillInstructionLevel.Matter:
                var section = request.MatterId is { } matterId
                    ? await db.PrebillMatters.AsNoTracking().Where(s => s.PrebillId == id && s.MatterId == matterId).Select(s => new { s.Id, s.MatterId }).FirstOrDefaultAsync(ct)
                    : null;
                if (section is null)
                {
                    return Outcome<IReadOnlyList<PrebillInstructionView>>.Invalid("matterId", "matter-not-on-prebill", "Choose a Matter of this Pre-bill.");
                }

                if (!MayEditSection(actor))
                {
                    return Outcome<IReadOnlyList<PrebillInstructionView>>.Forbid();
                }

                created.Add(PrebillInstruction.Create(id, level, kind, section.Id, section.MatterId, null, null, null, text, key, actor.Login, now));
                detail["matters"] = 1;
                break;

            default: // Line, Instalment
                var lineIds = (request.LineIds ?? []).Distinct().ToList();
                if (lineIds.Count is 0 or > MaxLines)
                {
                    return Outcome<IReadOnlyList<PrebillInstructionView>>.Invalid("lineIds", "line-count", $"Choose between 1 and {MaxLines} lines.");
                }

                var lines = await db.PrebillLines.AsNoTracking().Where(l => l.PrebillId == id && lineIds.Contains(l.Id))
                    .Select(l => new { l.Id, l.Kind, l.SourceId, l.MatterId }).ToListAsync(ct);
                if (lines.Count != lineIds.Count)
                {
                    return Outcome<IReadOnlyList<PrebillInstructionView>>.Invalid("lineIds", "line-not-on-prebill", "Some lines are not on this Pre-bill.");
                }

                if (lines.Any(l => (l.Kind == PrebillLineKind.Instalment) != (level == PrebillInstructionLevel.Instalment)))
                {
                    return Outcome<IReadOnlyList<PrebillInstructionView>>.Invalid("level", "line-level", "Instalment lines take instalment instructions; other lines take line instructions.");
                }

                if (!MayEditSection(actor))
                {
                    return Outcome<IReadOnlyList<PrebillInstructionView>>.Forbid();
                }

                var matterIds = lines.Select(l => l.MatterId).Distinct().ToList();
                var sections = await db.PrebillMatters.AsNoTracking().Where(s => s.PrebillId == id && matterIds.Contains(s.MatterId))
                    .Select(s => new { s.Id, s.MatterId }).ToDictionaryAsync(s => s.MatterId, s => s.Id, ct);
                var n = 0;
                foreach (var l in lines.OrderBy(l => lineIds.IndexOf(l.Id)))
                {
                    // The first row carries the request's key; the others its numbered children, so a retry finds them all (RetriedAsync).
                    var rowKey = key is null ? null : n == 0 ? key : $"{key}:{n.ToString(CultureInfo.InvariantCulture)}";
                    created.Add(PrebillInstruction.Create(id, level, kind, sections[l.MatterId], l.MatterId, l.Id, l.SourceId, null, text, rowKey, actor.Login, now));
                    n++;
                }

                detail["lines"] = lines.Count;
                detail["matters"] = matterIds.Count;
                break;
        }

        if (await db.PrebillInstructions.CountAsync(i => i.PrebillId == id, ct) + created.Count > MaxPerPrebill)
        {
            return Outcome<IReadOnlyList<PrebillInstructionView>>.Invalid("lineIds", "too-many-instructions", $"A Pre-bill holds at most {MaxPerPrebill} instructions.");
        }

        if (created[0].TextKey is { } textKey && await db.PrebillInstructions.AsNoTracking().Where(i => i.TextKey == textKey).Select(i => (Guid?)i.Id).FirstOrDefaultAsync(ct) is { } existing)
        {
            return TextExists<IReadOnlyList<PrebillInstructionView>>(existing);
        }

        detail["after"] = Excerpt(text);
        db.PrebillInstructions.AddRange(created);
        db.PrebillEvents.Add(PrebillEvent.Record(id, PrebillEventKind.Instruction, actor.Login, now, prebill.Version, detail: Json(detail)));
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            // A concurrent request made the same text, or the same retried request got there first: answer as it did.
            db.ChangeTracker.Clear();
            if (key is not null && await RetriedAsync(key, ct) is { Count: > 0 } raced)
            {
                return Outcome<IReadOnlyList<PrebillInstructionView>>.Ok(await ViewsAsync(raced, ct));
            }

            if (created[0].TextKey is { } k && await db.PrebillInstructions.AsNoTracking().Where(i => i.TextKey == k).Select(i => (Guid?)i.Id).FirstOrDefaultAsync(ct) is { } other)
            {
                return TextExists<IReadOnlyList<PrebillInstructionView>>(other);
            }

            throw;
        }

        return Outcome<IReadOnlyList<PrebillInstructionView>>.Ok(await ViewsAsync(created, ct));
    }

    /// <summary>Changes the text; a stale version is a conflict. The same text again (a retry) answers the current row.</summary>
    public async Task<Outcome<PrebillInstructionView>> UpdateAsync(Guid id, Guid instructionId, UpdateInstruction request, Actor actor, CancellationToken ct)
    {
        var state = await db.Prebills.AsNoTracking().Where(p => p.Id == id).Select(p => new { p.State, p.Version }).FirstOrDefaultAsync(ct);
        var instruction = state is null ? null : await db.PrebillInstructions.FirstOrDefaultAsync(i => i.Id == instructionId && i.PrebillId == id, ct);
        if (state is null || instruction is null)
        {
            return Outcome<PrebillInstructionView>.Missing();
        }

        if (!MayWrite(instruction.Level, actor))
        {
            return Outcome<PrebillInstructionView>.Forbid();
        }

        if (TextProblem(request.Text, out var text) is { } bad)
        {
            return Outcome<PrebillInstructionView>.Invalid([bad]);
        }

        if (instruction.Text == text)
        {
            return Outcome<PrebillInstructionView>.Ok((await ViewsAsync([instruction], ct))[0]);
        }

        if (state.State != PrebillState.InReview)
        {
            return NotInReview<PrebillInstructionView>();
        }

        if (request.Version != instruction.Version)
        {
            return Outcome<PrebillInstructionView>.Conflict();
        }

        var before = instruction.Text;
        var now = clock.Now;
        instruction.Edit(text, actor.Login, now);
        db.PrebillEvents.Add(PrebillEvent.Record(id, PrebillEventKind.Instruction, actor.Login, now, state.Version, detail: Json(Detail(instruction, "edited", before, text))));
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Outcome<PrebillInstructionView>.Conflict();
        }

        return Outcome<PrebillInstructionView>.Ok((await ViewsAsync([instruction], ct))[0]);
    }

    /// <summary>Deletes it. Already gone (a retry) is a success; a stale version is a conflict.</summary>
    public async Task<Outcome<bool>> DeleteAsync(Guid id, Guid instructionId, int? version, Actor actor, CancellationToken ct)
    {
        var state = await db.Prebills.AsNoTracking().Where(p => p.Id == id).Select(p => new { p.State, p.Version }).FirstOrDefaultAsync(ct);
        if (state is null)
        {
            return Outcome<bool>.Missing();
        }

        var instruction = await db.PrebillInstructions.FirstOrDefaultAsync(i => i.Id == instructionId && i.PrebillId == id, ct);
        if (instruction is null)
        {
            return Outcome<bool>.Ok(true);
        }

        if (!MayWrite(instruction.Level, actor))
        {
            return Outcome<bool>.Forbid();
        }

        if (state.State != PrebillState.InReview)
        {
            return NotInReview<bool>();
        }

        if (version is { } v && v != instruction.Version)
        {
            return Outcome<bool>.Conflict();
        }

        db.PrebillInstructions.Remove(instruction);
        db.PrebillEvents.Add(PrebillEvent.Record(id, PrebillEventKind.Instruction, actor.Login, clock.Now, state.Version, detail: Json(Detail(instruction, "deleted", instruction.Text, null))));
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Outcome<bool>.Conflict();
        }

        return Outcome<bool>.Ok(true);
    }

    /// <summary>
    /// <i>Compor</i> (spec §3.7; SISJURI <c>OperacoesPreFatRedacaoF.pas:85-104</c>): a section's invoice text built from its entries'
    /// Narratives in day order, joined by ". ", or the arrangement's <i>Redação</i>; never saved, so the reviewer edits it first. Reads the
    /// lines 200 at a time and stops at the text limit, so a section of 30,000 lines costs a few pages.
    /// </summary>
    public async Task<Outcome<ComposedText>> ComposeAsync(Guid id, ComposeText request, Actor actor, CancellationToken ct)
    {
        var prebill = await db.Prebills.AsNoTracking().Where(p => p.Id == id).Select(p => new { p.ArrangementId }).FirstOrDefaultAsync(ct);
        if (prebill is null)
        {
            return Outcome<ComposedText>.Missing();
        }

        if (request.Source == ComposeSource.Arrangement)
        {
            if (!(request.MatterId is null ? actor.Can(Permissions.PrebillsReviewEdit) : MayEditSection(actor)))
            {
                return Outcome<ComposedText>.Forbid();
            }

            var narrative = await db.Arrangements.AsNoTracking().Where(a => a.Id == prebill.ArrangementId).Select(a => a.Narrative).FirstOrDefaultAsync(ct) ?? "";
            return Outcome<ComposedText>.Ok(new ComposedText(Clip(narrative), 0, narrative.Length > PrebillInstruction.TextMaxLength));
        }

        if (request.MatterId is not { } matterId || !await db.PrebillMatters.AnyAsync(s => s.PrebillId == id && s.MatterId == matterId, ct))
        {
            return Outcome<ComposedText>.Invalid("matterId", "matter-not-on-prebill", "Choose a Matter of this Pre-bill.");
        }

        if (!MayEditSection(actor))
        {
            return Outcome<ComposedText>.Forbid();
        }

        var text = new StringBuilder();
        var used = 0;
        var truncated = false;
        (DateOnly Day, Guid Id)? after = null;
        while (!truncated)
        {
            var query = db.PrebillLines.AsNoTracking()
                .Where(l => l.PrebillId == id && l.MatterId == matterId && (l.Kind == PrebillLineKind.Time || l.Kind == PrebillLineKind.TimeInFixedFee));
            if (after is { } a)
            {
                query = query.Where(l => l.Day > a.Day || (l.Day == a.Day && l.Id.CompareTo(a.Id) > 0));
            }

            var page = await query.OrderBy(l => l.Day).ThenBy(l => l.Id).Take(200).Select(l => new { l.Day, l.Id, l.SourceId }).ToListAsync(ct);
            if (page.Count == 0)
            {
                break;
            }

            var narratives = await items.TextsAsync(page.Select(l => l.SourceId).ToList(), ct);
            foreach (var line in page)
            {
                var part = narratives.GetValueOrDefault(line.SourceId)?.Narrative?.Trim().TrimEnd('.').Trim();
                if (string.IsNullOrEmpty(part))
                {
                    continue;
                }

                if (text.Length + (text.Length == 0 ? 0 : 2) + part.Length + 1 > PrebillInstruction.TextMaxLength)
                {
                    truncated = true;
                    break;
                }

                text.Append(text.Length == 0 ? "" : ". ").Append(part);
                used++;
            }

            after = (page[^1].Day, page[^1].Id);
        }

        if (text.Length > 0)
        {
            text.Append('.');
        }

        return Outcome<ComposedText>.Ok(new ComposedText(text.ToString(), used, truncated));
    }

    /// <summary>
    /// <i>Replicar</i> (spec §3.7; LegalDesk 12 <c>ReplicarRedacaoPreFatura</c>): the Pre-bill's text of a kind copied to the chosen
    /// sections, or to every section, 500 at a time. A section that has its own text keeps it unless <c>overwrite</c>. One event.
    /// </summary>
    public async Task<Outcome<ReplicateResult>> ReplicateAsync(Guid id, ReplicateText request, Actor actor, CancellationToken ct)
    {
        var prebill = await db.Prebills.AsNoTracking().Where(p => p.Id == id).Select(p => new { p.State, p.Version }).FirstOrDefaultAsync(ct);
        if (prebill is null)
        {
            return Outcome<ReplicateResult>.Missing();
        }

        if (!actor.Can(Permissions.PrebillsReviewEdit))
        {
            return Outcome<ReplicateResult>.Forbid();
        }

        if (prebill.State != PrebillState.InReview)
        {
            return NotInReview<ReplicateResult>();
        }

        var kind = request.Kind ?? PrebillInstructionKind.InvoiceText;
        if (!PrebillInstruction.Prints(kind))
        {
            return Outcome<ReplicateResult>.Invalid("kind", "kind-not-allowed", "Only invoice texts and service phrases are replicated.");
        }

        if (request.MatterIds is { Count: > MaxLines })
        {
            return Outcome<ReplicateResult>.Invalid("matterIds", "matter-count", $"Choose at most {MaxLines} Matters, or all of them.");
        }

        var key = PrebillInstruction.KeyFor(id, kind, null);
        var source = await db.PrebillInstructions.AsNoTracking().Where(i => i.TextKey == key).Select(i => i.Text).FirstOrDefaultAsync(ct);
        if (source is null)
        {
            return Outcome<ReplicateResult>.Invalid("kind", "no-prebill-text", "Write the Pre-bill's text first.");
        }

        var wanted = request.MatterIds?.Distinct().ToList();
        var now = clock.Now;
        int created = 0, replaced = 0, kept = 0, position = -1;
        while (true)
        {
            var query = db.PrebillMatters.AsNoTracking().Where(s => s.PrebillId == id && s.Position > position);
            if (wanted is not null)
            {
                query = query.Where(s => wanted.Contains(s.MatterId));
            }

            var sections = await query.OrderBy(s => s.Position).Take(MaxLines).Select(s => new { s.Id, s.MatterId, s.Position }).ToListAsync(ct);
            if (sections.Count == 0)
            {
                break;
            }

            var keys = sections.Select(s => PrebillInstruction.KeyFor(id, kind, s.MatterId)!).ToList();
            var existing = await db.PrebillInstructions.Where(i => i.PrebillId == id && keys.Contains(i.TextKey!)).ToDictionaryAsync(i => i.MatterId!.Value, ct);
            foreach (var s in sections)
            {
                if (existing.GetValueOrDefault(s.MatterId) is { } own)
                {
                    if (request.Overwrite && own.Text != source)
                    {
                        own.Edit(source, actor.Login, now);
                        replaced++;
                    }
                    else
                    {
                        kept++;
                    }
                }
                else
                {
                    db.PrebillInstructions.Add(PrebillInstruction.Create(id, PrebillInstructionLevel.Matter, kind, s.Id, s.MatterId, null, null, null, source, null, actor.Login, now));
                    created++;
                }
            }

            position = sections[^1].Position;
            if (sections.Count < MaxLines)
            {
                break;
            }
        }

        if (wanted is not null && created + replaced + kept != wanted.Count)
        {
            db.ChangeTracker.Clear();
            return Outcome<ReplicateResult>.Invalid("matterIds", "matter-not-on-prebill", "Some Matters are not on this Pre-bill.");
        }

        if (await db.PrebillInstructions.CountAsync(i => i.PrebillId == id, ct) + created > MaxPerPrebill)
        {
            db.ChangeTracker.Clear();
            return Outcome<ReplicateResult>.Invalid("matterIds", "too-many-instructions", $"A Pre-bill holds at most {MaxPerPrebill} instructions.");
        }

        if (created + replaced > 0)
        {
            db.PrebillEvents.Add(PrebillEvent.Record(id, PrebillEventKind.Instruction, actor.Login, now, prebill.Version, detail: Json(new Dictionary<string, object?>
            {
                ["action"] = "replicated",
                ["level"] = nameof(PrebillInstructionLevel.Matter),
                ["kind"] = kind.ToString(),
                ["matters"] = created + replaced,
                ["after"] = Excerpt(source),
            })));
            try
            {
                await db.SaveChangesAsync(ct);
            }
            catch (DbUpdateException)
            {
                db.ChangeTracker.Clear();
                return Outcome<ReplicateResult>.Conflict(); // someone wrote a section's text meanwhile: the screen reloads and asks again
            }
        }

        return Outcome<ReplicateResult>.Ok(new ReplicateResult(created, replaced, kept));
    }

    /// <summary>Who may write an instruction at this level (spec §3.7).</summary>
    private static bool MayWrite(PrebillInstructionLevel level, Actor actor) =>
        level is PrebillInstructionLevel.Prebill or PrebillInstructionLevel.Payor ? actor.Can(Permissions.PrebillsReviewEdit) : MayEditSection(actor);

    /// <summary>
    /// "Anyone who may edit the section" (spec §3.2): a <c>prebills.review-edit</c> holder; the section's own reviewer joins with the
    /// Section Reviewer (plan step 7), which checks it here.
    /// </summary>
    private static bool MayEditSection(Actor actor) => actor.Can(Permissions.PrebillsReviewEdit);

    /// <summary>The rows a request with this key created, in the order it created them (its key, then its numbered children).</summary>
    private async Task<List<PrebillInstruction>> RetriedAsync(string key, CancellationToken ct)
    {
        var children = key + ":";
        var rows = await db.PrebillInstructions.AsNoTracking().Where(i => i.RequestKey == key || i.RequestKey!.StartsWith(children))
            .Take(MaxLines).ToListAsync(ct);
        // Another client's key may start with this one ("k:x"): only this key and its numbered children count.
        int? Place(PrebillInstruction i) => i.RequestKey == key ? 0
            : int.TryParse(i.RequestKey![children.Length..], NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n + 1 : null;
        return rows.Where(i => Place(i) is not null).OrderBy(Place).ToList();
    }

    private async Task<IReadOnlyList<PrebillInstructionView>> ViewsAsync(IReadOnlyCollection<PrebillInstruction> rows, CancellationToken ct)
    {
        var matterIds = rows.Where(r => r.MatterId is not null).Select(r => r.MatterId!.Value).Distinct().ToList();
        var info = matterIds.Count == 0 ? new Dictionary<Guid, MatterSummary>() : await matters.GetAsync(matterIds, ct);
        return rows.Select(r => new PrebillInstructionView(
            r.Id, r.Level, r.Kind, r.MatterId, r.MatterId is { } m ? info.GetValueOrDefault(m)?.Code : null, r.LineId, r.SourceId, r.PayorPosition, r.Text,
            r.CreatedBy, r.CreatedAt, r.EditedBy, r.EditedAt, r.Version)).ToList();
    }

    private static FieldProblem? TextProblem(string? input, out string text)
    {
        text = input?.Trim() ?? "";
        return text.Length == 0
            ? new FieldProblem("text", "required", "Write the text.")
            : text.Length > PrebillInstruction.TextMaxLength
                ? new FieldProblem("text", "too-long", $"At most {PrebillInstruction.TextMaxLength} characters.")
                : null;
    }

    private static HashSet<int> PayorPositions(string snapshot)
    {
        var positions = new HashSet<int>();
        using var json = JsonDocument.Parse(snapshot);
        if (json.RootElement.TryGetProperty("payors", out var payors) && payors.ValueKind == JsonValueKind.Array)
        {
            foreach (var payor in payors.EnumerateArray())
            {
                if (payor.TryGetProperty("position", out var p) && p.TryGetInt32(out var n))
                {
                    positions.Add(n);
                }
            }
        }

        return positions;
    }

    private static Dictionary<string, object?> Detail(PrebillInstruction i, string action, string? before, string? after)
    {
        var detail = new Dictionary<string, object?> { ["action"] = action, ["level"] = i.Level.ToString(), ["kind"] = i.Kind.ToString(), ["before"] = Excerpt(before) };
        if (after is not null)
        {
            detail["after"] = Excerpt(after);
        }

        if (i.PayorPosition is { } p)
        {
            detail["payor"] = p;
        }

        if (i.LineId is not null)
        {
            detail["lines"] = 1;
        }

        if (i.MatterId is not null)
        {
            detail["matters"] = 1;
        }

        return detail;
    }

    private static string? Excerpt(string? text) => text is null ? null : text.Length <= ExcerptLength ? text : text[..(ExcerptLength - 1)] + "…";

    private static string Clip(string text) => text.Length <= PrebillInstruction.TextMaxLength ? text : text[..PrebillInstruction.TextMaxLength];

    private static string Json(Dictionary<string, object?> detail) => JsonSerializer.Serialize(detail.Where(p => p.Value is not null).ToDictionary());

    private static Outcome<T> NotInReview<T>() => new(default, [new FieldProblem("", "invalid-state", "This Pre-bill is no longer in review.")], Stale: true);

    private static Outcome<T> TextExists<T>(Guid existing) => new(default, [new FieldProblem("kind", "text-exists", existing.ToString())], Stale: true);

    private readonly record struct Cursor(DateTimeOffset At, Guid Id)
    {
        public override string ToString() => $"{At.UtcTicks.ToString(CultureInfo.InvariantCulture)}_{Id:N}";

        public static Cursor? Parse(string? text) =>
            text?.Split('_') is [var ticks, var id] && long.TryParse(ticks, NumberStyles.None, CultureInfo.InvariantCulture, out var t) && Guid.TryParseExact(id, "N", out var g)
                ? new Cursor(new DateTimeOffset(t, TimeSpan.Zero), g)
                : null;
    }
}

public sealed record PrebillInstructionQuery(PrebillInstructionLevel? Level, PrebillInstructionKind? Kind, Guid? MatterId, Guid? LineId, string? After, int PageSize);

public sealed record PrebillInstructionView(
    Guid Id, PrebillInstructionLevel Level, PrebillInstructionKind Kind, Guid? MatterId, string? MatterCode, Guid? LineId, Guid? SourceId, int? PayorPosition, string Text,
    string CreatedBy, DateTimeOffset CreatedAt, string? EditedBy, DateTimeOffset? EditedAt, int Version);

public sealed record PrebillInstructionPage(IReadOnlyList<PrebillInstructionView> Items, string? Next, int PageSize);

public sealed record CreateInstruction(PrebillInstructionLevel? Level, PrebillInstructionKind? Kind, Guid? MatterId, IReadOnlyList<Guid>? LineIds, int? PayorPosition, string? Text);

public sealed record UpdateInstruction(int Version, string? Text);

[System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter<ComposeSource>))]
public enum ComposeSource
{
    /// <summary>The section's Narratives in day order.</summary>
    Narratives,

    /// <summary>The Billing Arrangement's <i>Redação</i> (LegalDesk 12 <c>ComporRedacaoFromCaso</c>; SISJURI "da pasta").</summary>
    Arrangement,
}

public sealed record ComposeText(Guid? MatterId, ComposeSource Source = ComposeSource.Narratives);

public sealed record ComposedText(string Text, int Lines, bool Truncated);

public sealed record ReplicateText(PrebillInstructionKind? Kind, IReadOnlyList<Guid>? MatterIds, bool Overwrite);

public sealed record ReplicateResult(int Created, int Replaced, int Kept);
