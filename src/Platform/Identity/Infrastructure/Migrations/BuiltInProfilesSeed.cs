using LegalDesk.Platform.Identity.Contracts;
using Microsoft.EntityFrameworkCore.Migrations;
using Keys = LegalDesk.Platform.Identity.Contracts.BuiltInProfiles;

namespace LegalDesk.Platform.Identity.Infrastructure.Migrations;

/// <summary>
/// The Profiles every Tenant starts with (ADR-0036 §5), inserted by the <c>BuiltInProfiles</c> migration on both databases.
/// <b>Frozen:</b> a migration must insert the same rows forever, so never edit this. To give built-in Profiles a new
/// Permission, write a new migration that grants it to the rows whose <c>built_in_key</c> still exists (the Tenant may have
/// deleted or changed them). Names are in pt-BR, like the rest of a Brazilian Tenant's data; the Tenant renames them freely.
/// </summary>
internal static class BuiltInProfilesSeed
{
    private static readonly DateTimeOffset At = new(2026, 11, 29, 0, 0, 0, TimeSpan.Zero);

    private static readonly string[] Registers = [Permissions.ClientsEdit, Permissions.MattersEdit];

    private static readonly (Guid Id, string Key, string Name, string Description, bool IsDefault, bool All, string[] Permissions)[] Profiles =
    [
        (new("0192b5c0-0000-7000-8000-000000000001"), Keys.Administrator, "Administrador",
            "Pode tudo, inclusive perfis, usuários e configuração, e não está sujeito às regras de lançamento de horas. Não pode ser alterado.", false, true, []),
        (new("0192b5c0-0000-7000-8000-000000000002"), Keys.Partner, "Sócio revisor",
            "Cadastra clientes e casos, lança as próprias horas, vê as horas de todos e altera o profissional revisado. Sujeito às regras de lançamento.", false, false,
            [.. Registers, Permissions.TimeEntriesRecord, Permissions.TimeEntriesViewAll, Permissions.TimeEntriesChangeBilledAs]),
        (new("0192b5c0-0000-7000-8000-000000000003"), Keys.Lawyer, "Advogado",
            "Cadastra clientes e casos e lança as próprias horas, sujeito às regras de lançamento. Perfil de quem ainda não tem perfil.", true, false,
            [.. Registers, Permissions.TimeEntriesRecord]),
        (new("0192b5c0-0000-7000-8000-000000000004"), Keys.Paralegal, "Paralegal",
            "Cadastra clientes e casos e lança as próprias horas, sujeito às regras de lançamento.", false, false,
            [.. Registers, Permissions.TimeEntriesRecord]),
        (new("0192b5c0-0000-7000-8000-000000000005"), Keys.Trainee, "Estagiário",
            "Lança as próprias horas, sujeito às regras de lançamento, e consulta clientes e casos.", false, false,
            [Permissions.TimeEntriesRecord]),
        (new("0192b5c0-0000-7000-8000-000000000006"), Keys.Secretary, "Secretariado",
            "Cadastra clientes e casos e lança horas para outros profissionais (por exemplo, para um sócio), sujeito às regras de lançamento.", false, false,
            [.. Registers, Permissions.TimeEntriesRecord, Permissions.TimeEntriesRecordForOthers]),
        (new("0192b5c0-0000-7000-8000-000000000007"), Keys.BillingClerk, "Faturista",
            "Vê e corrige as horas de todos, altera o profissional revisado e não está sujeito às regras de caso encerrado, período fechado e limite diário.", false, false,
            [.. Registers, Permissions.TimeEntriesRecord, Permissions.TimeEntriesViewAll, Permissions.TimeEntriesRecordForOthers,
             Permissions.TimeEntriesChangeBilledAs, Permissions.TimeEntriesClosedMatter, Permissions.TimeEntriesClosedPeriod, Permissions.TimeEntriesOverDailyCap]),
        (new("0192b5c0-0000-7000-8000-000000000008"), Keys.ReadOnly, "Somente consulta",
            "Consulta clientes, casos e as próprias horas, sem alterar nada.", false, false, []),
    ];

    public static void Up(MigrationBuilder migrationBuilder, bool oracle)
    {
        string N(string column) => oracle ? column.ToUpperInvariant() : column;
        foreach (var p in Profiles)
        {
            migrationBuilder.InsertData(
                N("profile"),
                [N("id"), N("built_in_key"), N("name"), N("name_key"), N("description"), N("default_slot"), N("all_permissions"), N("created_by"), N("created_at"), N("updated_by"), N("updated_at"), N("version")],
                [p.Id, p.Key, p.Name, p.Name.ToUpperInvariant(), p.Description, p.IsDefault ? "default" : null, p.All, "system", At, "system", At, 0]);
            foreach (var permission in p.Permissions)
            {
                migrationBuilder.InsertData(N("profile_permission"), [N("profile_id"), N("permission")], [p.Id, permission]);
            }
        }
    }

    public static void Down(MigrationBuilder migrationBuilder, bool oracle)
    {
        string N(string column) => oracle ? column.ToUpperInvariant() : column;
        foreach (var p in Profiles)
        {
            foreach (var permission in p.Permissions)
            {
                migrationBuilder.DeleteData(N("profile_permission"), [N("profile_id"), N("permission")], [p.Id, permission]);
            }

            migrationBuilder.DeleteData(N("profile"), N("id"), p.Id);
        }
    }
}
