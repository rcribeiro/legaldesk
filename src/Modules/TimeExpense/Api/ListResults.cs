using LegalDesk.Platform.Tenancy.Contracts.Lists;
using Microsoft.AspNetCore.Http;

namespace LegalDesk.Modules.TimeExpense.Api;

/// <summary>Answers for list requests (docs/ux/list-parity.md).</summary>
internal static class ListResults
{
    /// <summary>
    /// A sort key, filter field, operator or value the list doesn't accept: 400, with the problems in the usual shape; a field the
    /// User's Profile doesn't show is 422 <c>field-not-permitted</c> (ADR-0036 §11).
    /// </summary>
    public static IResult Problems(IReadOnlyList<ListProblem> problems) =>
        problems.Any(p => p.Code == "field-not-permitted")
            ? Results.UnprocessableEntity(new { message = "Your profile can't filter or sort by some of these fields.", problems })
            : Results.BadRequest(new { message = "Some list filters or sort keys are not valid.", problems });
}
