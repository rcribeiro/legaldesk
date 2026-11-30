using LegalDesk.Platform.Calendar.Application;
using LegalDesk.Platform.Calendar.Contracts;
using LegalDesk.Platform.Calendar.Domain;
using LegalDesk.Platform.Identity.Contracts;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace LegalDesk.Platform.Calendar.Api;

/// <summary>
/// Firm Holidays and business days (ADR-0042). Any signed-in User reads them (the Timesheet shows holidays); changing them
/// needs <c>configuration.manage</c>, like the Tenant Settings they work with.
/// </summary>
internal static class CalendarEndpoints
{
    /// <summary>The longest range <c>/api/business-days</c> answers: a little over a year.</summary>
    private const int MaxDays = 400;

    public static void Map(IEndpointRouteBuilder endpoints)
    {
        var read = endpoints.MapGroup("/api/firm-holidays").RequireAuthorization().WithTags("Calendar");
        var admin = endpoints.MapGroup("/api/firm-holidays").RequirePermission(Permissions.ConfigurationManage).WithTags("Calendar");

        // scope: one Holiday Scope; officeId: that Office's calendar (its own holidays and every one it inherits, ADR-0054 §3).
        read.MapGet("/", async (int? year, HolidayScope? scope, Guid? officeId, FirmHolidayService service, CancellationToken ct) =>
            Results.Ok((await service.ListAsync(year, scope, officeId, ct)).Select(FirmHolidayResponse.From)));

        read.MapGet("/{id:guid}", async (Guid id, FirmHolidayService service, CancellationToken ct) =>
            await service.GetAsync(id, ct) is { } h ? Results.Ok(FirmHolidayResponse.From(h)) : Results.NotFound());

        admin.MapPost("/", async (FirmHolidayRequest request, FirmHolidayService service, HttpContext http, CancellationToken ct) =>
            ToHttp(await service.CreateAsync(request.ToInput(), User(http), ct), created: true));

        admin.MapPut("/{id:guid}", async (Guid id, FirmHolidayRequest request, FirmHolidayService service, HttpContext http, CancellationToken ct) =>
            ToHttp(await service.UpdateAsync(id, request.Version ?? 0, request.ToInput(), User(http), ct)));

        // Import a year (ADR-0054 §9-§10): the preview lists what would be added; the import saves the ticked lines.
        admin.MapPost("/import/preview", async (HolidayImportPreviewRequest request, HolidayImportService import, CancellationToken ct) =>
        {
            var outcome = await import.PreviewAsync(request.Year ?? 0, request.Csv, ct);
            return outcome.Value is { } lines
                ? Results.Ok(lines)
                : Results.UnprocessableEntity(new { message = "Some fields need attention.", problems = outcome.Problems });
        });

        admin.MapPost("/import", async (HolidayImportRequest request, HolidayImportService import, HttpContext http, CancellationToken ct) =>
        {
            var outcome = await import.ImportAsync(request.Year ?? 0, request.Csv, request.Keys ?? [], User(http), ct);
            return outcome.Value is { } results
                ? Results.Ok(results)
                : Results.UnprocessableEntity(new { message = "Some fields need attention.", problems = outcome.Problems });
        });

        admin.MapDelete("/{id:guid}", async (Guid id, int? version, FirmHolidayService service, CancellationToken ct) =>
        {
            var outcome = await service.DeleteAsync(id, version, ct);
            return outcome.Value is not null ? Results.NoContent() : ToHttp(outcome);
        });

        // The business days of a range and the holidays in it, for screens that count them (the Hours Target, the Timesheet).
        endpoints.MapGet("/api/business-days", async (DateOnly from, DateOnly to, Guid? officeId, IBusinessDays businessDays, CancellationToken ct) =>
        {
            if (to < from || to.DayNumber - from.DayNumber > MaxDays)
            {
                return Results.UnprocessableEntity(new
                {
                    message = "Some fields need attention.",
                    problems = new[] { new FieldProblem("to", "invalid-range", $"Ask for at most {MaxDays} days, with 'to' on or after 'from'.") },
                });
            }

            var calendar = await businessDays.GetAsync(officeId, ct);
            var holidays = new List<BusinessDayHoliday>();
            for (var day = from; day <= to; day = day.AddDays(1))
            {
                if (calendar.HolidayOn(day) is { } name)
                {
                    holidays.Add(new(day, name, calendar.PartialHoursOff(day)));
                }
            }

            return Results.Ok(new BusinessDaysResponse(calendar.BusinessDays(from, to).ToList(), holidays, calendar.TimeZone.Id));
        }).RequireAuthorization().WithTags("Calendar");
    }

    private static string User(HttpContext http) => http.User.Identity?.Name ?? "unknown";

    private static IResult ToHttp(Outcome<FirmHoliday> outcome, bool created = false) => outcome switch
    {
        { NotFound: true } => Results.NotFound(),
        { Stale: true } => Results.Conflict(new { message = "This holiday changed since you loaded it. Reload it and try again." }),
        { Value: { } h } => created ? Results.Created($"/api/firm-holidays/{h.Id}", FirmHolidayResponse.From(h)) : Results.Ok(FirmHolidayResponse.From(h)),
        _ => Results.UnprocessableEntity(new { message = "Some fields need attention.", problems = outcome.Problems }),
    };
}

/// <summary>A holiday as sent: its scope (default the whole firm) and the scope's key; hours off empty for the whole day.</summary>
internal sealed record FirmHolidayRequest(
    int? Version, DateOnly? Date, bool? EveryYear, string? Name, HolidayScope? Scope = null, string? CountryCode = null, string? Uf = null,
    string? MunicipalityCode = null, Guid? OfficeId = null, decimal? HoursOff = null, bool? CountsForDeadlines = null, string? Code = null)
{
    public FirmHolidayInput ToInput() => new(Date, EveryYear, Name, Scope, CountryCode, Uf, MunicipalityCode, OfficeId, HoursOff, CountsForDeadlines, Code);
}

internal sealed record FirmHolidayResponse(
    Guid Id, int Version, DateOnly Date, bool EveryYear, string Name, string? LegacyId, HolidayScope Scope, string? CountryCode, string? Uf,
    string? MunicipalityCode, Guid? OfficeId, decimal? HoursOff, bool CountsForDeadlines, string? Code, HolidaySource Source)
{
    public static FirmHolidayResponse From(FirmHoliday h) => new(
        h.Id, h.Version, h.Date, h.EveryYear, h.Name, h.LegacyId, h.Scope, h.CountryCode, h.Uf, h.MunicipalityCode, h.OfficeId, h.HoursOff,
        h.CountsForDeadlines, h.Code, h.Source);
}

/// <summary>A holiday in the range; <paramref name="HoursOff"/> when it is a partial day.</summary>
internal sealed record BusinessDayHoliday(DateOnly Date, string Name, decimal? HoursOff);

/// <summary>The business days of the range in order, the holidays that fall in it, and the calendar's time zone.</summary>
internal sealed record BusinessDaysResponse(IReadOnlyList<DateOnly> BusinessDays, IReadOnlyList<BusinessDayHoliday> Holidays, string TimeZone);

/// <summary>The year to import and, optionally, a CSV's text (at most 1 MB).</summary>
internal sealed record HolidayImportPreviewRequest(int? Year, string? Csv);

/// <summary>The year and CSV previewed, and the keys of the lines the User ticked (the server builds the lines again).</summary>
internal sealed record HolidayImportRequest(int? Year, string? Csv, IReadOnlyList<string>? Keys);
