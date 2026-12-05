using System.Globalization;
using System.Text;
using System.Text.Json;
using LegalDesk.Modules.Billing.Domain;
using LegalDesk.Modules.Billing.Infrastructure;
using LegalDesk.Modules.Legal.Contracts;
using LegalDesk.Modules.TimeExpense.Contracts;
using LegalDesk.Platform.Identity.Contracts;
using LegalDesk.Platform.Tenancy.Contracts.Lists;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Modules.Billing.Application.Prebills;

/// <summary>
/// Instructions and invoice texts on a Pre-bill (docs/specs/prebill-review.md §3.7): at Pre-bill, Matter, line, Payor and instalment
/// level (LegalDesk 12 <c>FAT_PREFATURA_INSTRUCAO</c>), of three kinds: <i>Instrução ao faturamento</i> (internal), <i>Texto da
/// fatura</i> and <i>Frase de serviço</i> (stored now, printed by the Invoice slices). Each change is one Pre-bill event. Every write
/// runs in one transaction under the section locks of spec §3.8.8 and re-reads the header's state there, so none commits after the
/// Pre-bill left review; reads are keyset pages of 50 by creation.
/// <para>
/// Who writes (§3.7, §3.13): Pre-bill and Payor level need <c>prebills.review-edit</c>; Matter, line and instalment level, anyone who
/// may edit the section. Until Section Reviewers arrive (plan step 7), that is a <c>prebills.review-edit</c> holder too.
/// </para>
/// </summary>
internal sealed class PrebillInstructions(BillingDbContext db, IMatterDirectory matters, IPrebillItems items, IProfessionalDirectory professionals, BillingClock clock,
    PrebillReviewOptions options)
{
    public const int PageSizeMax = 50;

    /// <summary>
    /// The Instruções tab's sort and filter (ux-v2 §6 "Other grids", step 8c): level, kind, the text (contains), who wrote it and when,
    /// in the database over the Pre-bill's instructions (≤ 5,000), keyset in any order (ADR-0048). The text filters but does not
    /// sort; when sorts but doesn't filter (the list grammar has no instant conditions).
    /// </summary>
    public static readonly ListFields<PrebillInstruction> Fields = new ListFields<PrebillInstruction>()
        .Enum("level", i => i.Level)
        .Enum("kind", i => i.Kind)
        .Text("text", i => i.Text, sortable: false)
        .Text("by", i => i.CreatedBy)
        .Instant("at", i => i.CreatedAt)
        .ThenBy(i => i.Id);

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

        if (q.Criteria is { } criteria)
        {
            // A sort or filter (step 8c): the same page size and views; the caller checked the cursor (CursorProblems).
            var keyed = await criteria.PageAsync(criteria.Filter(query), db.Database, i => i, q.After, pageSize, ct);
            return new PrebillInstructionPage(await ViewsAsync(keyed.Items.ToList(), ct), keyed.Next, pageSize);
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
    /// (<c>text-exists</c>, its id in the body), so the screen edits the one there. Validation reads without locks; the write then runs
    /// in one transaction under the locks of <see cref="WriteAsync{T}"/>, which re-checks the state, the count and the text.
    /// </summary>
    public async Task<Outcome<IReadOnlyList<PrebillInstructionView>>> CreateAsync(Guid id, CreateInstruction request, string? requestKey, Actor actor, CancellationToken ct)
    {
        var prebill = await db.Prebills.AsNoTracking().Where(p => p.Id == id).Select(p => new { p.Id, p.Snapshot }).FirstOrDefaultAsync(ct);
        if (prebill is null)
        {
            return Outcome<IReadOnlyList<PrebillInstructionView>>.Missing();
        }

        var key = requestKey is null ? null : $"{id:N}:{requestKey}";
        if (key is not null && await RetriedAsync(key, ct) is { Count: > 0 } done)
        {
            return Outcome<IReadOnlyList<PrebillInstructionView>>.Ok(await ViewsAsync(done, ct));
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

        // Pre-bill and Payor level: review-edit only. Matter, line and instalment level: also the sections' own reviewer, checked below
        // once the sections are known.
        if (level is PrebillInstructionLevel.Prebill or PrebillInstructionLevel.Payor && !actor.Can(Permissions.PrebillsReviewEdit))
        {
            return Outcome<IReadOnlyList<PrebillInstructionView>>.Forbid();
        }

        var now = clock.Now;
        var created = new List<PrebillInstruction>();
        List<int>? positions = null; // null: the Pre-bill and Payor levels lock every section (§3.8.8)
        var detail = new Dictionary<string, object?> { ["action"] = "added", ["level"] = level.ToString(), ["kind"] = kind.ToString() };
        switch (level)
        {
            case PrebillInstructionLevel.Prebill:
                created.Add(PrebillInstruction.Create(id, level, kind, null, null, null, null, null, text, key, actor.Login, now));
                break;

            case PrebillInstructionLevel.Payor:
                if (request.PayorPosition is not { } position || !PayorPositions(prebill.Snapshot).Contains(position))
                {
                    return Outcome<IReadOnlyList<PrebillInstructionView>>.Invalid("payorPosition", "payor-not-on-prebill", "Choose a Payor of this Pre-bill.");
                }

                created.Add(PrebillInstruction.Create(id, level, kind, null, null, null, null, position, text, key, actor.Login, now));
                detail["payor"] = position;
                break;

            case PrebillInstructionLevel.Matter:
                var section = request.MatterId is { } matterId
                    ? await db.PrebillMatters.AsNoTracking().Where(s => s.PrebillId == id && s.MatterId == matterId).Select(s => new { s.Id, s.MatterId, s.Position }).FirstOrDefaultAsync(ct)
                    : null;
                if (section is null)
                {
                    return Outcome<IReadOnlyList<PrebillInstructionView>>.Invalid("matterId", "matter-not-on-prebill", "Choose a Matter of this Pre-bill.");
                }

                created.Add(PrebillInstruction.Create(id, level, kind, section.Id, section.MatterId, null, null, null, text, key, actor.Login, now));
                positions = [section.Position];
                detail["matters"] = 1;
                break;

            default: // Line, Instalment
                var lineIds = (request.LineIds ?? []).Distinct().ToList();
                if (lineIds.Count is 0 or > MaxLines)
                {
                    return Outcome<IReadOnlyList<PrebillInstructionView>>.Invalid("lineIds", "line-count", $"Choose between 1 and {MaxLines} lines.");
                }

                var lines = await db.PrebillLines.AsNoTracking().Where(l => l.PrebillId == id && lineIds.Contains(l.Id))
                    .Select(l => new { l.Id, l.Kind, l.SourceId, l.MatterId, l.MatterPosition }).ToListAsync(ct);
                if (lines.Count != lineIds.Count)
                {
                    return Outcome<IReadOnlyList<PrebillInstructionView>>.Invalid("lineIds", "line-not-on-prebill", "Some lines are not on this Pre-bill.");
                }

                if (lines.Any(l => (l.Kind == PrebillLineKind.Instalment) != (level == PrebillInstructionLevel.Instalment)))
                {
                    return Outcome<IReadOnlyList<PrebillInstructionView>>.Invalid("level", "line-level", "Instalment lines take instalment instructions; other lines take line instructions.");
                }

                positions = lines.Select(l => l.MatterPosition).Distinct().ToList();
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

        if (positions is not null && !await MayEditSectionsAsync(id, positions, actor, ct))
        {
            return Outcome<IReadOnlyList<PrebillInstructionView>>.Forbid();
        }

        detail["after"] = Excerpt(text);
        try
        {
            var written = await WriteAsync<bool>(id, positions, async version =>
            {
                if (await db.PrebillInstructions.CountAsync(i => i.PrebillId == id, ct) + created.Count > MaxPerPrebill)
                {
                    return Outcome<bool>.Invalid(CountPath(level), "too-many-instructions", $"A Pre-bill holds at most {MaxPerPrebill} instructions.");
                }

                if (created[0].TextKey is { } textKey && await db.PrebillInstructions.AsNoTracking().Where(i => i.TextKey == textKey).Select(i => (Guid?)i.Id).FirstOrDefaultAsync(ct) is { } existing)
                {
                    return TextExists<bool>(existing);
                }

                db.PrebillInstructions.AddRange(created);
                db.PrebillEvents.Add(PrebillEvent.Record(id, PrebillEventKind.Instruction, actor.Login, now, version, detail: Json(detail)));
                await db.SaveChangesAsync(ct);
                return Outcome<bool>.Ok(true);
            }, ct, SectionWriter(actor));
            return Succeeded(written) ? Outcome<IReadOnlyList<PrebillInstructionView>>.Ok(await ViewsAsync(created, ct)) : As<IReadOnlyList<PrebillInstructionView>>(written);
        }
        catch (DbUpdateException)
        {
            // The same retried request, or another one writing the same text, committed between our checks and our insert (the unique
            // request_key or text_key said so; the transaction is rolled back): answer as it did.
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
    }

    /// <summary>Changes the text under the locks of <see cref="WriteAsync{T}"/>; a stale version is a conflict. The same text again answers the row.</summary>
    public async Task<Outcome<PrebillInstructionView>> UpdateAsync(Guid id, Guid instructionId, UpdateInstruction request, Actor actor, CancellationToken ct)
    {
        var target = await TargetAsync(id, instructionId, ct);
        if (target is null)
        {
            return Outcome<PrebillInstructionView>.Missing();
        }

        if (!await MayWriteAsync(id, target, actor, ct))
        {
            return Outcome<PrebillInstructionView>.Forbid();
        }

        if (TextProblem(request.Text, out var text) is { } bad)
        {
            return Outcome<PrebillInstructionView>.Invalid([bad]);
        }

        if (await db.PrebillInstructions.AsNoTracking().FirstOrDefaultAsync(i => i.Id == instructionId && i.PrebillId == id, ct) is { } current && current.Text == text)
        {
            return Outcome<PrebillInstructionView>.Ok((await ViewsAsync([current], ct))[0]); // a retry of the same edit changes nothing
        }

        PrebillInstruction? edited = null;
        var outcome = await WriteAsync<bool>(id, target.Positions, async version =>
        {
            var instruction = await db.PrebillInstructions.FirstOrDefaultAsync(i => i.Id == instructionId && i.PrebillId == id, ct);
            if (instruction is null)
            {
                return Outcome<bool>.Missing();
            }

            edited = instruction;
            if (request.Version != instruction.Version)
            {
                return Outcome<bool>.Conflict();
            }

            var before = instruction.Text;
            var now = clock.Now;
            instruction.Edit(text, actor.Login, now);
            db.PrebillEvents.Add(PrebillEvent.Record(id, PrebillEventKind.Instruction, actor.Login, now, version, detail: Json(Detail(instruction, "edited", before, text))));
            await db.SaveChangesAsync(ct);
            return Outcome<bool>.Ok(true);
        }, ct, SectionWriter(actor));
        return Succeeded(outcome) && edited is not null ? Outcome<PrebillInstructionView>.Ok((await ViewsAsync([edited], ct))[0]) : As<PrebillInstructionView>(outcome);
    }

    /// <summary>Deletes it under the locks of <see cref="WriteAsync{T}"/>. Already gone (a retry) is a success; a stale version is a conflict.</summary>
    public async Task<Outcome<bool>> DeleteAsync(Guid id, Guid instructionId, int version, Actor actor, CancellationToken ct)
    {
        if (!await db.Prebills.AnyAsync(p => p.Id == id, ct))
        {
            return Outcome<bool>.Missing();
        }

        var target = await TargetAsync(id, instructionId, ct);
        if (target is null)
        {
            return Outcome<bool>.Ok(true);
        }

        if (!await MayWriteAsync(id, target, actor, ct))
        {
            return Outcome<bool>.Forbid();
        }

        return await WriteAsync<bool>(id, target.Positions, async prebillVersion =>
        {
            var instruction = await db.PrebillInstructions.FirstOrDefaultAsync(i => i.Id == instructionId && i.PrebillId == id, ct);
            if (instruction is null)
            {
                return Outcome<bool>.Ok(true);
            }

            if (version != instruction.Version)
            {
                return Outcome<bool>.Conflict();
            }

            db.PrebillInstructions.Remove(instruction);
            db.PrebillEvents.Add(PrebillEvent.Record(id, PrebillEventKind.Instruction, actor.Login, clock.Now, prebillVersion, detail: Json(Detail(instruction, "deleted", instruction.Text, null))));
            await db.SaveChangesAsync(ct);
            return Outcome<bool>.Ok(true);
        }, ct, SectionWriter(actor));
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
            if (!(request.MatterId is not { } forMatter ? actor.Can(Permissions.PrebillsReviewEdit) : await MayEditMatterAsync(id, forMatter, actor, ct)))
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

        if (!await MayEditMatterAsync(id, matterId, actor, ct))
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
    /// sections, or to every section (≤ 500, as every path that touches all sections, §3.8.8). A section that has its own text keeps it
    /// unless <c>overwrite</c>. One transaction under the locks of <see cref="WriteAsync{T}"/> (every section), one event.
    /// </summary>
    public async Task<Outcome<ReplicateResult>> ReplicateAsync(Guid id, ReplicateText request, Actor actor, CancellationToken ct)
    {
        if (!await db.Prebills.AnyAsync(p => p.Id == id, ct))
        {
            return Outcome<ReplicateResult>.Missing();
        }

        if (!actor.Can(Permissions.PrebillsReviewEdit))
        {
            return Outcome<ReplicateResult>.Forbid();
        }

        var kind = request.Kind ?? PrebillInstructionKind.InvoiceText;
        if (!PrebillInstruction.Prints(kind))
        {
            return Outcome<ReplicateResult>.Invalid("kind", "kind-not-allowed", "Only invoice texts and service phrases are replicated.");
        }

        var wanted = request.MatterIds?.Distinct().ToList();
        // How many sections it would touch, counted before anything is read or tracked.
        var count = wanted is null
            ? await db.PrebillMatters.CountAsync(s => s.PrebillId == id, ct)
            : await db.PrebillMatters.CountAsync(s => s.PrebillId == id && wanted.Contains(s.MatterId), ct);
        if ((wanted?.Count ?? count) > MaxLines)
        {
            return Outcome<ReplicateResult>.Invalid("matterIds", "matter-count", $"Choose at most {MaxLines} Matters at a time.");
        }

        if (wanted is not null && count != wanted.Count)
        {
            return Outcome<ReplicateResult>.Invalid("matterIds", "matter-not-on-prebill", "Some Matters are not on this Pre-bill.");
        }

        try
        {
            return await WriteAsync<ReplicateResult>(id, null, async version =>
            {
                var source = await db.PrebillInstructions.AsNoTracking().Where(i => i.TextKey == PrebillInstruction.KeyFor(id, kind, null)).Select(i => i.Text).FirstOrDefaultAsync(ct);
                if (source is null)
                {
                    return Outcome<ReplicateResult>.Invalid("kind", "no-prebill-text", "Write the Pre-bill's text first.");
                }

                var query = db.PrebillMatters.AsNoTracking().Where(s => s.PrebillId == id);
                if (wanted is not null)
                {
                    query = query.Where(s => wanted.Contains(s.MatterId));
                }

                var sections = await query.OrderBy(s => s.Position).Take(MaxLines).Select(s => new { s.Id, s.MatterId, s.Position }).ToListAsync(ct);
                var keys = sections.Select(s => PrebillInstruction.KeyFor(id, kind, s.MatterId)!).ToList();
                var existing = await db.PrebillInstructions.Where(i => i.PrebillId == id && keys.Contains(i.TextKey!)).ToDictionaryAsync(i => i.MatterId!.Value, ct);
                var now = clock.Now;
                int created = 0, replaced = 0, kept = 0;
                var changed = new List<int>();
                foreach (var s in sections)
                {
                    if (existing.GetValueOrDefault(s.MatterId) is { } own)
                    {
                        if (request.Overwrite && own.Text != source)
                        {
                            own.Edit(source, actor.Login, now);
                            changed.Add(s.Position);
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
                        changed.Add(s.Position);
                        created++;
                    }
                }

                if (await db.PrebillInstructions.CountAsync(i => i.PrebillId == id, ct) + created > MaxPerPrebill)
                {
                    return Outcome<ReplicateResult>.Invalid("matterIds", "too-many-instructions", $"A Pre-bill holds at most {MaxPerPrebill} instructions.");
                }

                if (created + replaced > 0)
                {
                    await BumpContentAsync(id, changed, ct);
                    db.PrebillEvents.Add(PrebillEvent.Record(id, PrebillEventKind.Instruction, actor.Login, now, version, detail: Json(new Dictionary<string, object?>
                    {
                        ["action"] = "replicated",
                        ["level"] = nameof(PrebillInstructionLevel.Matter),
                        ["kind"] = kind.ToString(),
                        ["matters"] = created + replaced,
                        ["after"] = Excerpt(source),
                    })));
                    await db.SaveChangesAsync(ct);
                }

                return Outcome<ReplicateResult>.Ok(new ReplicateResult(created, replaced, kept));
            }, ct);
        }
        catch (DbUpdateException)
        {
            return Outcome<ReplicateResult>.Conflict(); // unreachable under the section locks; kept as a safety net (the screen reloads)
        }
    }

    /// <summary>
    /// One write, in one transaction, in the lock order of spec §3.8.8 (row "Instruction"): the sections at <paramref name="positions"/>
    /// (level 3, position order, <c>FOR UPDATE</c>; null: every section, as the Pre-bill-level paths), never the header; then the header's
    /// state re-read without a lock, refusing with <c>prebill-not-in-review</c>; then <paramref name="body"/>, given the header's version,
    /// re-reads what it checks (the count, the text, the row's version) and saves. Committed only when the body succeeds; a lock held
    /// longer than 5 s answers <c>busy</c>.
    /// </summary>
    private async Task<Outcome<T>> WriteAsync<T>(Guid id, IReadOnlyCollection<int>? positions, Func<int, Task<Outcome<T>>> body, CancellationToken ct, Actor? sectionWriter = null)
    {
        if (options.BeforeInstructionLock is { } hook)
        {
            await hook(id);
        }

        db.ChangeTracker.Clear();
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        try
        {
            var locked = positions ?? await db.PrebillMatters.AsNoTracking().Where(s => s.PrebillId == id).Select(s => s.Position).ToListAsync(ct);
            await PrebillLocks.SectionsAsync(db, id, locked, ct);
            var header = await db.Prebills.AsNoTracking().Where(p => p.Id == id).Select(p => new { p.State, p.Version }).FirstAsync(ct);
            if (header.State != PrebillState.InReview)
            {
                return NotInReview<T>();
            }

            // A section's reviewer was checked without a lock: a conclusion or a delegation since then may have taken the section from
            // them. Again under the sections' locks, which every such act takes too (§3.8.8).
            if (sectionWriter is not null && positions is not null && !await MayEditSectionsAsync(id, positions, sectionWriter, ct))
            {
                return new(default, [], Forbidden: true);
            }

            var outcome = await PrebillLocks.GuardAsync(() => body(header.Version));
            if (Succeeded(outcome))
            {
                if (positions is { Count: > 0 })
                {
                    // A section's instructions are part of its content (§3.8.2): an edit sent against the old content_version is stale.
                    await BumpContentAsync(id, positions, ct);
                }

                await transaction.CommitAsync(ct);
            }

            return outcome;
        }
        catch (PrebillBusyException)
        {
            return new(default, [new FieldProblem("", PrebillBusyException.Code, "Someone else is saving this Pre-bill; try again.")], Stale: true);
        }
        finally
        {
            db.ChangeTracker.Clear();
        }
    }

    /// <summary>An instruction's level and the section positions its write locks (null: every section), read without a lock.</summary>
    private async Task<WriteTarget?> TargetAsync(Guid id, Guid instructionId, CancellationToken ct)
    {
        var row = await db.PrebillInstructions.AsNoTracking().Where(i => i.Id == instructionId && i.PrebillId == id)
            .Select(i => new { i.Level, i.SectionId }).FirstOrDefaultAsync(ct);
        if (row is null)
        {
            return null;
        }

        if (row.SectionId is not { } section)
        {
            return new(row.Level, null);
        }

        var position = await db.PrebillMatters.AsNoTracking().Where(s => s.Id == section).Select(s => s.Position).FirstAsync(ct);
        return new(row.Level, [position]);
    }

    /// <summary>Bumps the <c>content_version</c> of the sections at these positions; they are locked by this transaction.</summary>
    private Task BumpContentAsync(Guid id, IReadOnlyCollection<int> positions, CancellationToken ct) =>
        positions.Count == 0
            ? Task.CompletedTask
            : db.PrebillMatters.Where(s => s.PrebillId == id && positions.Contains(s.Position))
                .ExecuteUpdateAsync(u => u.SetProperty(s => s.ContentVersion, s => s.ContentVersion + 1), ct);

    private static bool Succeeded<T>(Outcome<T> o) => o.Problems.Count == 0 && !o.NotFound && !o.Stale && !o.Forbidden;

    private static Outcome<T> As<T>(Outcome<bool> o) => new(default, o.Problems, o.NotFound, o.Stale, o.Forbidden);

    private sealed record WriteTarget(PrebillInstructionLevel Level, IReadOnlyCollection<int>? Positions);

    /// <summary>Where a too-many answer points: the field the User filled for that level.</summary>
    private static string CountPath(PrebillInstructionLevel level) => level switch
    {
        PrebillInstructionLevel.Line or PrebillInstructionLevel.Instalment => "lineIds",
        PrebillInstructionLevel.Matter => "matterId",
        PrebillInstructionLevel.Payor => "payorPosition",
        _ => "text",
    };

    /// <summary>The actor whose section rights a write checks again under its locks: null for a review-edit holder, who needs no check.</summary>
    private static Actor? SectionWriter(Actor actor) => actor.Can(Permissions.PrebillsReviewEdit) ? null : actor;

    /// <summary>Who may change or delete an existing instruction (spec §3.7): by its level, and for a section's rows its sections.</summary>
    private Task<bool> MayWriteAsync(Guid id, WriteTarget target, Actor actor, CancellationToken ct) =>
        target.Level is PrebillInstructionLevel.Prebill or PrebillInstructionLevel.Payor || target.Positions is null
            ? Task.FromResult(actor.Can(Permissions.PrebillsReviewEdit))
            : MayEditSectionsAsync(id, target.Positions, actor, ct);

    /// <summary>
    /// "Anyone who may edit the section" (spec §3.2, §3.7): a <c>prebills.review-edit</c> holder, or the section's current Section Reviewer
    /// holding <c>prebills.review-own</c> while it is open (Pendente, Em revisão, Devolvida), for every section named. 1 query for the User's Professional and 1 for the
    /// sections when the User holds no review-edit; none otherwise.
    /// </summary>
    private async Task<bool> MayEditSectionsAsync(Guid id, IReadOnlyCollection<int> positions, Actor actor, CancellationToken ct)
    {
        if (actor.Can(Permissions.PrebillsReviewEdit))
        {
            return true;
        }

        // The Section Reviewer writes only while their Profile lets them review (owner decision 2026-12-04).
        var wanted = positions.Distinct().ToList();
        if (wanted.Count == 0 || !PrebillReviewerRights.ActsAsReviewer(actor) || await professionals.OfLoginAsync(actor.Login, ct) is not { } me)
        {
            return false;
        }

        var own = await db.PrebillMatters.AsNoTracking().CountAsync(s => s.PrebillId == id && wanted.Contains(s.Position) && s.ReviewerProfessionalId == me
            && (s.State == PrebillSectionState.Pending || s.State == PrebillSectionState.InReview || s.State == PrebillSectionState.Returned), ct);
        return own == wanted.Count;
    }

    private async Task<bool> MayEditMatterAsync(Guid id, Guid matterId, Actor actor, CancellationToken ct)
    {
        if (actor.Can(Permissions.PrebillsReviewEdit))
        {
            return true;
        }

        var position = await db.PrebillMatters.AsNoTracking().Where(s => s.PrebillId == id && s.MatterId == matterId).Select(s => (int?)s.Position).FirstOrDefaultAsync(ct);
        return position is { } p && await MayEditSectionsAsync(id, [p], actor, ct);
    }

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
        // An instalment row names its instalment ("3/12"): one read of those lines for the page (≤ 50, or ≤ 500 from one request).
        var instalmentLines = rows.Where(r => r.Level == PrebillInstructionLevel.Instalment && r.LineId is not null).Select(r => r.LineId!.Value).Distinct().ToList();
        var numbers = instalmentLines.Count == 0
            ? new Dictionary<Guid, string?>()
            : (await db.PrebillLines.AsNoTracking().Where(l => instalmentLines.Contains(l.Id)).Select(l => new { l.Id, l.Instalment }).ToListAsync(ct))
                .ToDictionary(l => l.Id, l => InstalmentNumber(l.Instalment));
        return rows.Select(r => new PrebillInstructionView(
            r.Id, r.Level, r.Kind, r.MatterId, r.MatterId is { } m ? info.GetValueOrDefault(m)?.Code : null, r.LineId, r.SourceId, r.PayorPosition,
            r.LineId is { } line ? numbers.GetValueOrDefault(line) : null, r.Text, r.CreatedBy, r.CreatedAt, r.EditedBy, r.EditedAt, r.Version)).ToList();
    }

    /// <summary>The "number" of an instalment line's JSON ("3/12"; "Number" on lines written before 2026-12-01), or null.</summary>
    private static string? InstalmentNumber(string? json)
    {
        if (string.IsNullOrEmpty(json))
        {
            return null;
        }

        try
        {
            using var doc = JsonDocument.Parse(json);
            return doc.RootElement.ValueKind == JsonValueKind.Object
                && (doc.RootElement.TryGetProperty("number", out var n) || doc.RootElement.TryGetProperty("Number", out n))
                ? n.ToString()
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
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

    private static Outcome<T> NotInReview<T>() => new(default, [new FieldProblem("", PrebillRecompute.NotInReview, "This Pre-bill is no longer in review.")], Stale: true);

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

public sealed record PrebillInstructionQuery(
    PrebillInstructionLevel? Level, PrebillInstructionKind? Kind, Guid? MatterId, Guid? LineId, string? After, int PageSize, ListCriteria<PrebillInstruction>? Criteria = null);

public sealed record PrebillInstructionView(
    Guid Id, PrebillInstructionLevel Level, PrebillInstructionKind Kind, Guid? MatterId, string? MatterCode, Guid? LineId, Guid? SourceId, int? PayorPosition,
    string? InstalmentNumber, string Text,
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
