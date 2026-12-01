using LegalDesk.Platform.Calendar.Contracts;
using LegalDesk.Platform.Configuration.Contracts;
using LegalDesk.Platform.Exports.Contracts;
using LegalDesk.Platform.Exports.Domain;
using LegalDesk.Platform.Exports.Infrastructure;
using LegalDesk.Platform.Storage.Contracts;
using LegalDesk.Platform.Tenancy.Contracts.Lists;
using Microsoft.EntityFrameworkCore;

namespace LegalDesk.Platform.Exports.Application;

/// <summary>
/// Writes an Export's file, the same way in the request (inline) and in the worker (ADR-0048 §5): the source's rows straight into
/// a multipart upload of the file store, the rows written recorded after each page (the progress bar), the upload aborted when the
/// write fails or is canceled, so no partial file is ever offered. Memory: one page of rows and one 8 MB part.
/// </summary>
/// <para>The file is in the language of the User who asked for it (their <c>locale</c> preference, pt-BR when they chose none):
/// headers, yes/no and enum labels; the columns keep their order (docs/specs/exports.md §4.9).</para>
internal sealed class ExportWriter(ExportsDbContext db, IFileStore files, ITenantSettings settings, TimeProvider clock, IUserPreferences preferences)
{
    public async Task WriteAsync(Export export, ListExport rows, CancellationToken ct)
    {
        var language = ListCsvLanguage.For(await preferences.GetAsync(export.RequestedBy, IUserPreferences.Locale, ct));
        export.Start(rows.Rows, clock.GetUtcNow());
        await db.SaveChangesAsync(ct);
        await using (var upload = await files.OpenWriteAsync(export.FileKeyFor(), ListCsv.ContentType, ct))
        {
            long written = 0;
            await rows.WriteAsync(upload.Content, async count =>
            {
                written = count;
                var id = export.Id;
                await db.Exports.Where(e => e.Id == id).ExecuteUpdateAsync(s => s.SetProperty(e => e.RowsWritten, (int)count), ct);
            }, language, ct);
            await upload.Content.FlushAsync(ct);
            await upload.CompleteAsync(ct);
            await db.Entry(export).ReloadAsync(ct);
            var days = (await settings.GetAsync(ct)).Integer(ExportSettings.FileRetentionDays);
            export.Ready((int)written, upload.Length, clock.GetUtcNow(), TimeSpan.FromDays(days is >= 1 and <= 30 ? days : 7));
        }

        await db.SaveChangesAsync(CancellationToken.None);
    }

    /// <summary>A file name with the moment the rows are read, in the Tenant's time zone: <c>casos-2026-11-29-1432.csv</c>.</summary>
    public string FileName(IListExportSource source) =>
        ListCsv.FileName(source.FileStem, TimeZoneInfo.ConvertTime(clock.GetUtcNow(), BusinessCalendar.DefaultTimeZone).DateTime);
}
