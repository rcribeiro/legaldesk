using LegalDesk.Modules.TimeExpense.Infrastructure;
using LegalDesk.Platform.Tenancy.Contracts;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace LegalDesk.Modules.TimeExpense;

/// <summary>Registers the TimeExpense module with a host. Timesheet, expenses and advances.</summary>
public static class TimeExpenseModule
{
    /// <summary>Module name, used for its migrations history table in each Tenant schema.</summary>
    public const string Name = "time_expense";

    public static IServiceCollection AddTimeExpenseModule(this IServiceCollection services)
    {
        services.AddTenantDbContext<TimeExpenseDbContext, OracleTimeExpenseDbContext>(Name);
        return services;
    }

    public static IEndpointRouteBuilder MapTimeExpenseEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGroup("/api/time-expense").RequireAuthorization();
        return endpoints;
    }
}
