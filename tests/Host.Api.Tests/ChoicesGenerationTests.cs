using System.Net;
using System.Net.Http.Json;
using LegalDesk.Modules.Legal.Contracts;
using LegalDesk.Modules.Legal.Domain;
using LegalDesk.Modules.Legal.Infrastructure;
using LegalDesk.Modules.TimeExpense.Domain;
using LegalDesk.Modules.TimeExpense.Infrastructure;
using LegalDesk.Platform.Messaging.Contracts;
using LegalDesk.Platform.Tenancy;
using LegalDesk.Platform.Tenancy.Application;
using LegalDesk.TestSupport;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace LegalDesk.Host.Api.Tests;

/// <summary>
/// The review choices' version stamp (prebill-review-ux-v2 §11 "Combobox choices"): every Activity Type or Professional change moves
/// it in its own transaction, and a Person rename moves it through the outbox, so the cached choices are read again. Synthetic data.
/// </summary>
public sealed class ChoicesGenerationTests(DatabaseFixture database)
{
    [Fact]
    public async Task An_Activity_Type_change_and_a_Person_rename_each_move_the_choices_generation()
    {
        var ct = TestContext.Current.CancellationToken;
        const string tenant = "choices_gen";
        await using var api = new ApiFactory(database);
        await using (var scope = api.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<TenantProvisioner>().ProvisionAsync(tenant, "Synthetic Firm " + tenant, ct);
        }

        var admin = api.CreateClient().As("ana.admin", tenant, "tenant-admin", "user");
        var start = await GenerationAsync(api, tenant, ct);

        // A new Activity Type: the save itself moves it.
        await admin.PostAsJsonAsync("/api/activity-types", new { name = "Reunião fictícia" }, ct).OkAsync(ct, HttpStatusCode.Created);
        var afterType = await GenerationAsync(api, tenant, ct);
        Assert.True(afterType > start);

        // A Person renamed in Legal: an outbox message in the same transaction; its handler moves the stamp.
        Guid personId;
        await using (var scope = api.Services.CreateTenantScope(tenant))
        {
            var legal = scope.ServiceProvider.GetRequiredService<LegalDbContext>();
            var person = Person.Create(new PersonData(PersonKind.Individual, "Pessoa Fictícia"), "test", DateTimeOffset.UtcNow);
            legal.Persons.Add(person);
            await legal.SaveChangesAsync(ct);
            personId = person.Id;
        }

        await DrainAsync(api, tenant, ct);
        Assert.Equal(afterType, await GenerationAsync(api, tenant, ct)); // a new Person renames nobody

        await using (var scope = api.Services.CreateTenantScope(tenant))
        {
            var legal = scope.ServiceProvider.GetRequiredService<LegalDbContext>();
            var person = await legal.Persons.FirstAsync(p => p.Id == personId, ct);
            person.Update(new PersonData(PersonKind.Individual, "Pessoa Fictícia Renomeada"), "test", DateTimeOffset.UtcNow);
            await legal.SaveChangesAsync(ct);
        }

        Assert.Equal(afterType, await GenerationAsync(api, tenant, ct)); // not before the worker handles it
        await DrainAsync(api, tenant, ct);
        Assert.True(await GenerationAsync(api, tenant, ct) > afterType);
    }

    private static async Task<long> GenerationAsync(ApiFactory api, string tenant, CancellationToken ct)
    {
        await using var scope = api.Services.CreateTenantScope(tenant);
        var db = scope.ServiceProvider.GetRequiredService<TimeExpenseDbContext>();
        return await db.ChoiceGenerations.AsNoTracking().Where(g => g.Id == ChoicesGeneration.RowId).Select(g => g.Value).SingleAsync(ct);
    }

    private static async Task DrainAsync(ApiFactory api, string tenant, CancellationToken ct)
    {
        await using var scope = api.Services.CreateTenantScope(tenant);
        await scope.ServiceProvider.GetRequiredService<IOutboxDrain>().DrainAsync(PersonNamesChanged.Kind, ct);
    }
}
