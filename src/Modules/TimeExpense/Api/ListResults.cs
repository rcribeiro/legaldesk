using LegalDesk.Platform.Tenancy.Contracts.Lists;
using Microsoft.AspNetCore.Http;

namespace LegalDesk.Modules.TimeExpense.Api;

/// <summary>Answers for list requests (docs/ux/list-parity.md).</summary>
internal static class ListResults
{
    /// <summary>A sort key, filter field, operator or value the list doesn't accept: 400, with the problems in the usual shape.</summary>
    public static IResult Problems(IReadOnlyList<ListProblem> problems) =>
        Results.BadRequest(new { message = "Some list filters or sort keys are not valid.", problems });

    /// <summary>
    /// The export streamed as CSV, or 422 <c>export-too-large</c> when it holds more rows than its limit: never a partial file.
    /// </summary>
    public static IResult Export(ListExport export, string fileName, CancellationToken ct) => export.TooLarge
        ? Results.UnprocessableEntity(new
        {
            message = $"This export would have {export.Rows} rows; the limit is {export.Limit}. Narrow the filters and export again.",
            problems = new[] { new ListProblem("export", ListCsv.TooLargeCode, $"At most {export.Limit} rows; this export has {export.Rows}.") },
        })
        : Results.Stream(stream => export.WriteAsync(stream, ct), ListCsv.ContentType, fileName);
}
